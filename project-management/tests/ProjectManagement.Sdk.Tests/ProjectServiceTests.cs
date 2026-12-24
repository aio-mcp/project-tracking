using System.Text.Json;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Sdk.Tests;

public class ProjectServiceTests
{
    [Fact]
    public async Task CreateProject_WithDefaults_SetsActiveTimestampsAndActivity()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync("Website Redesign");

        Assert.StartsWith("prj_", project.Id);
        Assert.Equal("Website Redesign", project.Name);
        Assert.Equal(string.Empty, project.Description);
        Assert.Equal(ProjectStatus.Active, project.Status);
        Assert.Equal(host.Time.GetUtcNow(), project.CreatedAt);
        Assert.Equal(project.CreatedAt, project.UpdatedAt);
        Assert.Equal(project.CreatedAt, project.StartedAt);
        Assert.Null(project.CompletedAt);
        Assert.Empty(project.Tags);
        Assert.Empty(project.Metadata);

        var activity = await host.Activity.GetByProjectAsync(project.Id);
        var created = Assert.Single(activity, entry => entry.ActivityType == ActivityTypes.ProjectCreated);
        Assert.Equal(project.Id, created.TargetId);
        Assert.Equal(ProjectItemType.Project, created.TargetType);
    }

    [Fact]
    public async Task CreateProject_WithNameAndMetadata_RoundTripsThroughJson()
    {
        var host = new SdkTestHost();
        var project = await host.Projects.CreateProjectAsync(new CreateProjectRequest
        {
            Name = "  Market Study  ",
            Description = "Assess demand",
            Tags = ["research", "Q1", "RESEARCH"],
            Metadata = new Dictionary<string, JsonElement>
            {
                ["region"] = JsonSerializer.SerializeToElement("north"),
                ["budget"] = JsonSerializer.SerializeToElement(1200)
            },
            Author = "planner"
        });

        Assert.Equal("Market Study", project.Name);
        Assert.Equal(["research", "Q1"], project.Tags);
        Assert.Equal("north", project.Metadata["region"].GetString());
        Assert.Equal(1200, project.Metadata["budget"].GetInt32());

        var loaded = await host.Projects.GetProjectAsync(project.Id);
        Assert.NotNull(loaded);
        Assert.Equal(project, loaded);
        Assert.Equal("planner", (await host.Activity.GetByProjectAsync(project.Id)).First(e => e.ActivityType == ActivityTypes.ProjectCreated).Author);
    }

    [Fact]
    public async Task CreateProject_Validation_RejectsBadRequests()
    {
        var host = new SdkTestHost();
        var missingName = await Assert.ThrowsAsync<ValidationException>(() => host.Projects.CreateProjectAsync(new CreateProjectRequest { Name = "   " }));
        Assert.Equal("validation_failed", missingName.ErrorCode);

        var tooLong = await Assert.ThrowsAsync<ValidationException>(() => host.Projects.CreateProjectAsync(new CreateProjectRequest { Name = new string('x', 201) }));
        Assert.Equal("validation_failed", tooLong.ErrorCode);

        var badTag = await Assert.ThrowsAsync<ValidationException>(() => host.Projects.CreateProjectAsync(new CreateProjectRequest { Name = "P", Tags = ["ok", " "] }));
        Assert.Equal("validation_failed", badTag.ErrorCode);
    }

    [Fact]
    public async Task UpdateProject_ChangesFieldsAndMaintainsLifecycleTimestamps()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync("Original");
        var created = project.CreatedAt;
        host.Time.Advance(TimeSpan.FromHours(1));

        var updated = await host.Projects.UpdateProjectAsync(new UpdateProjectRequest
        {
            ProjectId = project.Id,
            Name = "Renamed",
            Description = "New description",
            Status = ProjectStatus.Completed,
            Tags = ["done"],
            Metadata = new Dictionary<string, JsonElement> { ["outcome"] = JsonSerializer.SerializeToElement("delivered") },
            Author = "lead"
        });

        Assert.Equal("Renamed", updated.Name);
        Assert.Equal("New description", updated.Description);
        Assert.Equal(ProjectStatus.Completed, updated.Status);
        Assert.Equal(["done"], updated.Tags);
        Assert.Equal(created, updated.CreatedAt);
        Assert.Equal(created, updated.StartedAt);
        Assert.Equal(host.Time.GetUtcNow(), updated.UpdatedAt);
        Assert.Equal(host.Time.GetUtcNow(), updated.CompletedAt);

        host.Time.Advance(TimeSpan.FromHours(1));
        var reopened = await host.Projects.UpdateProjectAsync(new UpdateProjectRequest
        {
            ProjectId = project.Id,
            Status = ProjectStatus.Active
        });
        Assert.Equal(ProjectStatus.Active, reopened.Status);
        Assert.Null(reopened.CompletedAt);
        Assert.Equal(created, reopened.StartedAt);

        var activity = await host.Activity.GetByProjectAsync(project.Id);
        Assert.True(activity.Count(entry => entry.ActivityType == ActivityTypes.ProjectUpdated) >= 2);
        Assert.Contains(activity, entry => entry.Author == "lead");
    }

    [Fact]
    public async Task UpdateProject_NoChanges_DoesNotRewrite()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync("Stable");
        host.Time.Advance(TimeSpan.FromMinutes(5));

        var result = await host.Projects.UpdateProjectAsync(new UpdateProjectRequest { ProjectId = project.Id, Name = "Stable" });

        Assert.Equal(project, result);
        Assert.Single(await host.Activity.GetByProjectAsync(project.Id), entry => entry.ActivityType == ActivityTypes.ProjectCreated);
    }

    [Fact]
    public async Task ArchiveProject_SetsArchivedAndIsIdempotent()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        host.Time.Advance(TimeSpan.FromHours(2));

        await host.Projects.ArchiveProjectAsync(project.Id);
        var archived = await host.Projects.GetProjectAsync(project.Id);
        Assert.NotNull(archived);
        Assert.Equal(ProjectStatus.Archived, archived!.Status);
        Assert.Equal(host.Time.GetUtcNow(), archived.UpdatedAt);
        Assert.Null(archived.CompletedAt);

        var archivedActivity = await host.Activity.GetByProjectAsync(project.Id);
        Assert.Single(archivedActivity, entry => entry.ActivityType == ActivityTypes.ProjectArchived);

        await host.Projects.ArchiveProjectAsync(project.Id);
        var afterSecond = await host.Activity.GetByProjectAsync(project.Id);
        Assert.Single(afterSecond, entry => entry.ActivityType == ActivityTypes.ProjectArchived);
    }

    [Fact]
    public async Task MissingProject_ReturnsNullOrThrowsNotFound()
    {
        var host = new SdkTestHost();
        Assert.Null(await host.Projects.GetProjectAsync("prj_missing"));

        var notFound = await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Projects.ArchiveProjectAsync("prj_missing"));
        Assert.Equal("not_found", notFound.ErrorCode);
        Assert.Equal("Project", notFound.EntityType);

        var invalid = await Assert.ThrowsAsync<ValidationException>(() => host.Projects.GetProjectAsync("../escape"));
        Assert.Equal("validation_failed", invalid.ErrorCode);
    }

    [Fact]
    public async Task DeleteProject_CascadesAllProjectOwnedDataAndKeepsOtherProjects()
    {
        var host = new SdkTestHost();
        var doomed = await host.CreateProjectAsync("Doomed");
        var kept = await host.CreateProjectAsync("Kept");
        var epic = await host.CreateEpicAsync(doomed.Id, "Doomed epic");
        var ticket = await host.CreateTicketAsync(doomed.Id, "Doomed ticket", epicId: epic.Id);
        var subtask = await host.CreateTicketAsync(doomed.Id, "Doomed subtask", parentTicketId: ticket.Id);
        var context = await host.AddContextAsync(ticket.Id, "Epic finding");
        var resource = await host.AssociateResourceAsync(ticket.Id);
        var projectComment = await host.AddCommentAsync(doomed.Id, ProjectItemType.Project, "project comment");
        var epicComment = await host.AddCommentAsync(epic.Id, ProjectItemType.Epic, "epic comment");
        var ticketComment = await host.AddCommentAsync(ticket.Id, ProjectItemType.Ticket, "ticket comment");
        var projectStatus = await host.AddStatusAsync("lead", "Project status update", projectId: doomed.Id);
        var ticketStatus = await host.AddStatusAsync("lead", "Ticket status update", ticketId: ticket.Id);
        var keptTicket = await host.CreateTicketAsync(kept.Id, "Kept ticket");

        Assert.Contains(doomed.Id, host.Storage.Raw["project.json"]);

        await host.Projects.DeleteProjectAsync(doomed.Id);

        Assert.Null(await host.Projects.GetProjectAsync(doomed.Id));
        Assert.NotNull(await host.Projects.GetProjectAsync(kept.Id));
        var remainingProjects = await host.Projects.GetProjectsAsync();
        Assert.Equal(kept.Id, Assert.Single(remainingProjects).Id);

        var idsToDisappear = new[] { doomed.Id, epic.Id, ticket.Id, subtask.Id, context.Id, resource.Id, projectComment.Id, epicComment.Id, ticketComment.Id, projectStatus.Id, ticketStatus.Id };
        foreach (var id in idsToDisappear)
        {
            Assert.DoesNotContain(host.Storage.Raw.Keys, key => key.Contains(id, StringComparison.Ordinal));
        }

        Assert.DoesNotContain(host.Storage.Raw.Keys, key => key.StartsWith("activity/", StringComparison.Ordinal) && host.Storage.Raw[key].Contains(doomed.Id, StringComparison.Ordinal));

        Assert.NotNull(await host.Tickets.GetAsync(keptTicket.Id));
        Assert.NotEmpty(await host.Activity.GetByProjectAsync(kept.Id));
        Assert.DoesNotContain(await host.Tickets.GetByProjectAsync(kept.Id), ticket => ticket.Id != keptTicket.Id);
    }

    [Fact]
    public async Task GetProjectSummary_ReportsCountsProgressAndStatusBreakdowns()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync("Summary Project");
        var epic1 = await host.CreateEpicAsync(project.Id, "Completed epic", TicketStatus.Completed);
        var epic2 = await host.CreateEpicAsync(project.Id, "Active epic", TicketStatus.InProgress);

        var completed = await host.CreateTicketAsync(project.Id, "Completed ticket", epicId: epic1.Id, status: TicketStatus.Completed);
        await host.CreateTicketAsync(project.Id, "In-progress ticket", epicId: epic2.Id, status: TicketStatus.InProgress);
        await host.CreateTicketAsync(project.Id, "Blocked ticket", status: TicketStatus.Blocked);
        await host.CreateTicketAsync(project.Id, "Cancelled ticket", status: TicketStatus.Cancelled);
        var subtask = await host.CreateTicketAsync(project.Id, "Subtask", parentTicketId: completed.Id);

        await host.AddContextAsync(subtask.Id, "Measurement", "14.2%", TicketContextTypes.Measurement);
        await host.AddContextAsync(completed.Id, "Decision", "Chosen approach", TicketContextTypes.Decision);
        await host.AddCommentAsync(epic1.Id, ProjectItemType.Epic, "Epic note");
        await host.AddStatusAsync("lead", "Project update", projectId: project.Id);
        await host.AddStatusAsync("lead", "Ticket update", ticketId: completed.Id);
        await host.AssociateResourceAsync(completed.Id, "Final report", "report");

        var summary = await host.Projects.GetProjectSummaryAsync(project.Id);

        Assert.Equal(project.Id, summary.Project.Id);
        Assert.Equal(2, summary.EpicCount);
        Assert.Equal(5, summary.TicketCount);
        Assert.Equal(1, summary.CompletedTicketCount);
        Assert.Equal(1, summary.InProgressTicketCount);
        Assert.Equal(1, summary.BlockedTicketCount);
        Assert.Equal(1, summary.CancelledTicketCount);
        Assert.Equal(1, summary.SubtaskCount);
        Assert.Equal(25, summary.ProgressPercent);
        Assert.Equal(1, summary.TicketsByStatus[nameof(TicketStatus.Completed)]);
        Assert.Equal(1, summary.TicketsByStatus[nameof(TicketStatus.Cancelled)]);
        Assert.Equal(1, summary.TicketsByStatus[nameof(TicketStatus.Backlog)]);
        Assert.Equal(1, summary.EpicsByStatus[nameof(TicketStatus.Completed)]);
        Assert.Equal(1, summary.EpicsByStatus[nameof(TicketStatus.InProgress)]);
        Assert.Equal(2, summary.ContextCount);
        Assert.Equal(1, summary.CommentCount);
        Assert.Equal(2, summary.StatusMessageCount);
        Assert.Equal(1, summary.ResourceCount);
        Assert.True(summary.ActivityCount > 0);
        Assert.Equal(host.Time.GetUtcNow(), summary.GeneratedAt);
    }

    [Fact]
    public async Task MultipleProjects_UsePrimaryProjectFileAndSecondaryFiles()
    {
        var host = new SdkTestHost();
        var first = await host.CreateProjectAsync("First");
        host.Time.Advance(TimeSpan.FromMinutes(10));
        var second = await host.CreateProjectAsync("Second");

        Assert.True(host.Storage.Raw.ContainsKey("project.json"));
        Assert.True(host.Storage.Raw.ContainsKey($"projects/{second.Id}.json"));
        Assert.False(host.Storage.Raw.ContainsKey($"projects/{first.Id}.json"));

        var projects = await host.Projects.GetProjectsAsync();
        Assert.Equal([first.Id, second.Id], projects.Select(p => p.Id));

        await host.Projects.DeleteProjectAsync(first.Id);
        host.Time.Advance(TimeSpan.FromMinutes(10));
        var third = await host.CreateProjectAsync("Third");

        Assert.True(host.Storage.Raw.ContainsKey("project.json"));
        Assert.Contains(third.Id, host.Storage.Raw["project.json"]);
        Assert.Contains(second.Id, host.Storage.Raw[$"projects/{second.Id}.json"]);
        Assert.DoesNotContain(first.Id, host.Storage.Raw["project.json"]);

        var remaining = await host.Projects.GetProjectsAsync();
        Assert.Equal([second.Id, third.Id], remaining.Select(p => p.Id));
    }
}
