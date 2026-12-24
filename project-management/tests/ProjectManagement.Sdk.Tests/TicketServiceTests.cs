using System.Text.Json;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;
using ProjectManagement.Sdk.Services;

namespace ProjectManagement.Sdk.Tests;

public class TicketServiceTests
{
    [Fact]
    public async Task CreateTicket_WithDefaults_SetsBacklogNormalTaskAndTimestamps()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id, "First task");

        Assert.StartsWith("tkt_", ticket.Id);
        Assert.Equal(project.Id, ticket.ProjectId);
        Assert.Null(ticket.EpicId);
        Assert.Null(ticket.ParentTicketId);
        Assert.Equal("First task", ticket.Title);
        Assert.Equal(string.Empty, ticket.Description);
        Assert.Equal(TicketStatus.Backlog, ticket.Status);
        Assert.Equal(Priority.Normal, ticket.Priority);
        Assert.Equal(TicketTypes.Task, ticket.Type);
        Assert.Null(ticket.Assignee);
        Assert.Equal(host.Time.GetUtcNow(), ticket.CreatedAt);
        Assert.Equal(ticket.CreatedAt, ticket.UpdatedAt);
        Assert.Null(ticket.StartedAt);
        Assert.Null(ticket.CompletedAt);
        Assert.Null(ticket.DueDate);
        Assert.Empty(ticket.Tags);
        Assert.Empty(ticket.Metadata);
        Assert.Empty(ticket.Dependencies);

        var activity = await host.Activity.GetByProjectAsync(project.Id);
        var created = Assert.Single(activity, entry => entry.ActivityType == ActivityTypes.TicketCreated);
        Assert.Equal(ticket.Id, created.TargetId);
        Assert.Equal(ProjectItemType.Ticket, created.TargetType);
    }

    [Fact]
    public async Task CreateTicket_SupportsCustomTypesMetadataAndCompletedTimestamps()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.Tickets.CreateAsync(new CreateTicketRequest
        {
            ProjectId = project.Id,
            Title = "Sample plot A",
            Description = "Collect soil samples",
            Type = "SampleCollection",
            Priority = Priority.High,
            Assignee = "Field lead",
            Status = TicketStatus.Completed,
            DueDate = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero),
            Tags = ["field", "soil"],
            Metadata = new Dictionary<string, JsonElement> { ["plot"] = JsonSerializer.SerializeToElement("A") },
            Author = "researcher"
        });

        Assert.Equal("SampleCollection", ticket.Type);
        Assert.Equal(TicketStatus.Completed, ticket.Status);
        Assert.Equal(ticket.CreatedAt, ticket.StartedAt);
        Assert.Equal(ticket.CreatedAt, ticket.CompletedAt);
        Assert.Equal("A", ticket.Metadata["plot"].GetString());
        Assert.Equal("researcher", (await host.Activity.GetByProjectAsync(project.Id)).First(e => e.ActivityType == ActivityTypes.TicketCreated).Author);
    }

    [Fact]
    public async Task CreateTicket_ValidatesProjectEpicAndFields()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var otherProject = await host.CreateProjectAsync("Other");
        var otherEpic = await host.CreateEpicAsync(otherProject.Id, "Other epic");

        var missingProject = await Assert.ThrowsAsync<EntityNotFoundException>(() => host.CreateTicketAsync("prj_missing"));
        Assert.Equal("not_found", missingProject.ErrorCode);

        var missingTitle = await Assert.ThrowsAsync<ValidationException>(() => host.CreateTicketAsync(project.Id, "   "));
        Assert.Equal("validation_failed", missingTitle.ErrorCode);

        var crossProjectEpic = await Assert.ThrowsAsync<ValidationException>(() =>
            host.CreateTicketAsync(project.Id, "Ticket", epicId: otherEpic.Id));
        Assert.Equal("validation_failed", crossProjectEpic.ErrorCode);

        var invalidStatus = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Tickets.CreateAsync(new CreateTicketRequest { ProjectId = project.Id, Title = "T", Status = (TicketStatus)999 }));
        Assert.Equal("validation_failed", invalidStatus.ErrorCode);

        Assert.Null(await host.Tickets.GetAsync("tkt_missing"));
        await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.GetAsync("../bad"));
    }

    [Fact]
    public async Task UpdateTicket_ChangesFieldsRecordsActivityAndSupportsClearing()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var epic = await host.CreateEpicAsync(project.Id);
        var due = new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero);
        var ticket = await host.Tickets.CreateAsync(new CreateTicketRequest
        {
            ProjectId = project.Id,
            EpicId = epic.Id,
            Title = "Draft",
            Description = "Initial",
            DueDate = due
        });
        host.Time.Advance(TimeSpan.FromHours(1));

        var updated = await host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = ticket.Id,
            Title = "Final draft",
            Description = string.Empty,
            Status = TicketStatus.InProgress,
            Priority = Priority.High,
            Type = "Research",
            Assignee = "Dana",
            DueDate = due.AddDays(5),
            Tags = ["review"],
            Metadata = new Dictionary<string, JsonElement> { ["ticketType"] = JsonSerializer.SerializeToElement("analysis") },
            Author = "lead"
        });

        Assert.Equal("Final draft", updated.Title);
        Assert.Equal(string.Empty, updated.Description);
        Assert.Equal(TicketStatus.InProgress, updated.Status);
        Assert.Equal(Priority.High, updated.Priority);
        Assert.Equal("Research", updated.Type);
        Assert.Equal("Dana", updated.Assignee);
        Assert.Equal(due.AddDays(5), updated.DueDate);
        Assert.Equal(["review"], updated.Tags);
        Assert.Equal("analysis", updated.Metadata["ticketType"].GetString());
        Assert.Equal(host.Time.GetUtcNow(), updated.StartedAt);
        Assert.Equal(host.Time.GetUtcNow(), updated.UpdatedAt);
        Assert.Null(updated.CompletedAt);

        var types = (await host.Activity.GetByProjectAsync(project.Id)).Select(e => e.ActivityType).ToList();
        Assert.Contains(ActivityTypes.TicketStatusChanged, types);
        Assert.Contains(ActivityTypes.TicketPriorityChanged, types);
        Assert.Contains(ActivityTypes.TicketAssigned, types);
        Assert.Contains(ActivityTypes.TicketUpdated, types);

        host.Time.Advance(TimeSpan.FromMinutes(30));
        var cleared = await host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = ticket.Id,
            ClearAssignee = true,
            ClearEpicId = true,
            ClearDueDate = true
        });
        Assert.Null(cleared.Assignee);
        Assert.Null(cleared.EpicId);
        Assert.Null(cleared.DueDate);
        Assert.True(cleared.UpdatedAt > updated.UpdatedAt);

        var unchanged = await host.Tickets.UpdateAsync(new UpdateTicketRequest { TicketId = ticket.Id, Title = cleared.Title });
        Assert.Equal(cleared, unchanged);
    }

    [Fact]
    public async Task UpdateTicket_ValidatesConflictingClearFlagsAndEpicOwnership()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var otherProject = await host.CreateProjectAsync("Other");
        var otherEpic = await host.CreateEpicAsync(otherProject.Id);
        var ticket = await host.CreateTicketAsync(project.Id);

        await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = ticket.Id,
            ClearAssignee = true,
            Assignee = "Dana"
        }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = ticket.Id,
            ClearDueDate = true,
            DueDate = DateTimeOffset.UtcNow
        }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = ticket.Id,
            EpicId = otherEpic.Id
        }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = "tkt_missing",
            Title = "x"
        }));
    }

    [Fact]
    public async Task ChangeStatus_MaintainsStartedAndCompletedTimestamps()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var epic = await host.CreateEpicAsync(project.Id);
        var ticket = await host.CreateTicketAsync(project.Id, "Progressing", epicId: epic.Id);
        Assert.Null(ticket.StartedAt);
        Assert.Null(ticket.CompletedAt);

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var inProgress = await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.InProgress);
        Assert.Equal(host.Time.GetUtcNow(), inProgress.StartedAt);
        Assert.Null(inProgress.CompletedAt);

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var completed = await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Completed);
        Assert.Equal(inProgress.StartedAt, completed.StartedAt);
        Assert.Equal(host.Time.GetUtcNow(), completed.CompletedAt);

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var reopened = await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Open);
        Assert.Null(reopened.CompletedAt);
        Assert.Equal(inProgress.StartedAt, reopened.StartedAt);

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var backlog = await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Backlog);
        Assert.Null(backlog.StartedAt);
        Assert.Null(backlog.CompletedAt);

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var inReview = await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.InReview);
        Assert.Equal(host.Time.GetUtcNow(), inReview.StartedAt);
        Assert.Null(inReview.CompletedAt);

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var againCompleted = await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Completed);
        Assert.Equal(inReview.StartedAt, againCompleted.StartedAt);
        Assert.Equal(host.Time.GetUtcNow(), againCompleted.CompletedAt);

        var same = await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Completed);
        Assert.Equal(againCompleted, same);

        var activity = await host.Activity.GetByProjectAsync(project.Id);
        Assert.Equal(6, activity.Count(entry => entry.ActivityType == ActivityTypes.TicketStatusChanged));
        Assert.Equal(2, activity.Count(entry => entry.ActivityType == ActivityTypes.TicketCompleted));

        var progress = await host.Epics.GetProgressAsync(epic.Id);
        Assert.Equal(100, progress.ProgressPercent);

        var invalid = await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.ChangeStatusAsync(ticket.Id, (TicketStatus)999));
        Assert.Equal("validation_failed", invalid.ErrorCode);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Tickets.ChangeStatusAsync("tkt_missing", TicketStatus.Open));
    }

    [Fact]
    public async Task StrictWorkflow_RejectsDisallowedTransitions()
    {
        var workflow = new DefaultTicketWorkflow(new Dictionary<TicketStatus, IReadOnlyCollection<TicketStatus>>
        {
            [TicketStatus.Backlog] = [TicketStatus.Open],
            [TicketStatus.Open] = [TicketStatus.InProgress],
            [TicketStatus.InProgress] = [TicketStatus.Completed]
        });
        var host = new SdkTestHost(workflow: workflow);
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id);

        Assert.True(workflow.CanTransition(TicketStatus.Backlog, TicketStatus.Open));
        Assert.False(workflow.CanTransition(TicketStatus.Backlog, TicketStatus.Completed));
        Assert.Equal([TicketStatus.Open], workflow.GetAllowedTransitions(TicketStatus.Backlog));
        Assert.True(workflow.CanTransition(TicketStatus.Blocked, TicketStatus.Blocked));

        var rejected = await Assert.ThrowsAsync<InvalidStatusTransitionException>(() =>
            host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Completed));
        Assert.Equal("invalid_status_transition", rejected.ErrorCode);
        Assert.Equal(TicketStatus.Backlog, rejected.From);
        Assert.Equal(TicketStatus.Completed, rejected.To);

        var opened = await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Open);
        Assert.Equal(TicketStatus.Open, opened.Status);

        var viaUpdate = await Assert.ThrowsAsync<InvalidStatusTransitionException>(() => host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = ticket.Id,
            Status = TicketStatus.Cancelled
        }));
        Assert.Equal("invalid_status_transition", viaUpdate.ErrorCode);

        var inProgress = await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.InProgress);
        var completed = await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Completed);
        Assert.Equal(TicketStatus.InProgress, inProgress.Status);
        Assert.Equal(TicketStatus.Completed, completed.Status);
    }

    [Fact]
    public async Task DeleteTicket_CascadesSubtasksAndRelatedData_RemovesDependencyReferences_KeepsActivity()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var epic = await host.CreateEpicAsync(project.Id);
        var root = await host.CreateTicketAsync(project.Id, "Root", epicId: epic.Id);
        var child = await host.CreateTicketAsync(project.Id, "Child", parentTicketId: root.Id);
        var grandchild = await host.CreateTicketAsync(project.Id, "Grandchild", parentTicketId: child.Id);
        var unrelated = await host.CreateTicketAsync(project.Id, "Dependent outsider");
        var baseTicket = await host.CreateTicketAsync(project.Id, "Base prerequisite");

        await host.Tickets.AddDependencyAsync(root.Id, baseTicket.Id);
        await host.Tickets.AddDependencyAsync(unrelated.Id, root.Id);
        await host.Tickets.AddDependencyAsync(unrelated.Id, child.Id);

        var rootContext = await host.AddContextAsync(root.Id, "Root context");
        var childResource = await host.AssociateResourceAsync(child.Id, "Photo", "image");
        var rootComment = await host.AddCommentAsync(root.Id, ProjectItemType.Ticket, "Root comment");
        var childComment = await host.AddCommentAsync(child.Id, ProjectItemType.Ticket, "Child comment");
        var rootStatus = await host.AddStatusAsync("lead", "Root status", ticketId: root.Id);
        var childStatus = await host.AddStatusAsync("lead", "Child status", ticketId: child.Id);

        await host.Tickets.DeleteAsync(root.Id);

        Assert.Null(await host.Tickets.GetAsync(root.Id));
        Assert.Null(await host.Tickets.GetAsync(child.Id));
        Assert.Null(await host.Tickets.GetAsync(grandchild.Id));
        Assert.NotNull(await host.Tickets.GetAsync(unrelated.Id));
        Assert.NotNull(await host.Tickets.GetAsync(baseTicket.Id));

        var outsider = await host.Tickets.GetAsync(unrelated.Id);
        Assert.NotNull(outsider);
        Assert.Empty(outsider!.Dependencies);

        var baseAfter = await host.Tickets.GetAsync(baseTicket.Id);
        Assert.NotNull(baseAfter);
        Assert.Empty(baseAfter!.Dependencies);

        foreach (var id in new[] { rootContext.Id, childResource.Id, rootComment.Id, childComment.Id, rootStatus.Id, childStatus.Id })
        {
            Assert.DoesNotContain(host.Storage.Raw.Keys, key => key.Contains(id, StringComparison.Ordinal));
        }

        var rootActivity = await host.Activity.GetByTargetAsync(root.Id, ProjectItemType.Ticket);
        Assert.Contains(rootActivity, entry => entry.ActivityType == ActivityTypes.TicketDeleted);
        Assert.Contains(rootActivity, entry => entry.ActivityType == ActivityTypes.TicketCreated);
        Assert.Contains(rootActivity, entry => entry.ActivityType == ActivityTypes.TicketDependencyAdded);
        Assert.Contains(await host.Activity.GetByTargetAsync(child.Id, ProjectItemType.Ticket), entry => entry.ActivityType == ActivityTypes.TicketDeleted);
        Assert.Contains(await host.Activity.GetByTargetAsync(grandchild.Id, ProjectItemType.Ticket), entry => entry.ActivityType == ActivityTypes.TicketDeleted);

        var outsiderActivity = await host.Activity.GetByTargetAsync(unrelated.Id, ProjectItemType.Ticket);
        Assert.Contains(outsiderActivity, entry => entry.ActivityType == ActivityTypes.TicketUpdated && entry.Description.Contains("Removed dependencies", StringComparison.Ordinal));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Tickets.DeleteAsync("tkt_missing"));
    }

    [Fact]
    public async Task QueryTickets_FiltersByAllSupportedCriteriaAndPaginates()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var otherProject = await host.CreateProjectAsync("Other");
        var epic = await host.CreateEpicAsync(project.Id);

        await host.CreateTicketAsync(project.Id, "Fix login bug", epicId: epic.Id, type: TicketTypes.Bug, priority: Priority.High, status: TicketStatus.InProgress, assignee: "Alex", tags: ["auth", "urgent"]);
        await host.CreateTicketAsync(project.Id, "Write docs", type: TicketTypes.Documentation, priority: Priority.Low, assignee: "Sam", tags: ["docs"]);
        var research = await host.CreateTicketAsync(project.Id, "Research field sampling", type: TicketTypes.Research, priority: Priority.Normal, tags: ["field"]);
        await host.CreateTicketAsync(project.Id, "Collect samples", parentTicketId: research.Id, status: TicketStatus.Open, tags: ["field", "urgent"]);
        await host.CreateTicketAsync(otherProject.Id, "Other project ticket", tags: ["auth"]);

        var byStatus = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, Status = TicketStatus.InProgress });
        Assert.Equal("Fix login bug", Assert.Single(byStatus.Items).Title);

        var byPriority = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, Priority = Priority.High });
        Assert.Equal("Fix login bug", Assert.Single(byPriority.Items).Title);

        var byType = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, Type = "bug" });
        Assert.Equal("Fix login bug", Assert.Single(byType.Items).Title);

        var byAssignee = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, Assignee = "alex" });
        Assert.Equal("Fix login bug", Assert.Single(byAssignee.Items).Title);

        var byTags = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, Tags = ["field", "urgent"] });
        Assert.Equal("Collect samples", Assert.Single(byTags.Items).Title);

        var noTags = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, Tags = ["auth", "docs"] });
        Assert.Empty(noTags.Items);

        var byEpic = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, EpicId = epic.Id });
        Assert.Equal("Fix login bug", Assert.Single(byEpic.Items).Title);

        var byParent = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, ParentTicketId = research.Id });
        Assert.Equal("Collect samples", Assert.Single(byParent.Items).Title);

        var topLevel = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, TopLevelOnly = true, PageSize = 2 });
        Assert.Equal(3, topLevel.TotalCount);
        Assert.DoesNotContain(topLevel.Items, t => t.ParentTicketId is not null);

        var byText = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, Text = "sampling" });
        Assert.Equal("Research field sampling", Assert.Single(byText.Items).Title);

        var secondPage = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, Page = 2, PageSize = 2 });
        Assert.Equal(4, secondPage.TotalCount);
        Assert.Equal(2, secondPage.Items.Count);
        Assert.True(secondPage.HasNextPage == false);
        Assert.True(secondPage.HasPreviousPage);

        await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, Page = 0 }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, PageSize = 1000 }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Tickets.QueryAsync(new TicketQuery { ProjectId = "prj_missing" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, EpicId = "bad/id" }));
    }

    [Fact]
    public async Task GetTicketsByProjectAndEpic_ReturnsOrderedAndValidatesParents()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var epic = await host.CreateEpicAsync(project.Id, "Epic");
        var first = await host.CreateTicketAsync(project.Id, "First", epicId: epic.Id);
        host.Time.Advance(TimeSpan.FromMinutes(1));
        var second = await host.CreateTicketAsync(project.Id, "Second", epicId: epic.Id);
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.CreateTicketAsync(project.Id, "Third");

        var byProject = await host.Tickets.GetByProjectAsync(project.Id);
        Assert.Equal(3, byProject.Count);
        Assert.Equal(first.Id, byProject[0].Id);
        Assert.Equal(second.Id, byProject[1].Id);

        var byEpic = await host.Tickets.GetByEpicAsync(epic.Id);
        Assert.Equal([first.Id, second.Id], byEpic.Select(t => t.Id));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Tickets.GetByProjectAsync("prj_missing"));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Tickets.GetByEpicAsync("epc_missing"));
        await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.GetByEpicAsync("bad/id"));
    }
}
