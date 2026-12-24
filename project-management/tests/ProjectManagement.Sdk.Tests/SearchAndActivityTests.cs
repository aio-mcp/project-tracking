using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Sdk.Tests;

public class SearchAndActivityTests
{
    [Fact]
    public async Task UnifiedSearch_FindsAllEntityTypesAndIsProjectScoped()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync("Garden Accessibility Audit");
        await host.Projects.UpdateProjectAsync(new UpdateProjectRequest { ProjectId = project.Id, Tags = ["garden"] });
        var otherProject = await host.CreateProjectAsync("Other Project");

        var epic = await host.Epics.CreateAsync(new CreateEpicRequest
        {
            ProjectId = project.Id,
            Title = "Ramp replacements",
            Description = "Widen paths for accessibility and safe access",
            Status = TicketStatus.InProgress,
            Priority = Priority.High,
            Tags = ["construction", "accessibility"]
        });
        var ticket1 = await host.CreateTicketAsync(project.Id, "Survey entrance steps", type: TicketTypes.Investigation, priority: Priority.High, status: TicketStatus.InProgress, tags: ["survey", "accessibility"], epicId: epic.Id);
        var ticket2 = await host.CreateTicketAsync(project.Id, "Order ramp materials", type: TicketTypes.Task, priority: Priority.Normal, tags: ["procurement"]);
        await host.AddContextAsync(ticket1.Id, "Step height measurement", "18 cm rise at the main entrance", type: TicketContextTypes.Measurement, tags: ["measurement", "accessibility"]);
        await host.AssociateResourceAsync(ticket1.Id, "Site photo entrance", "image", "photos/entrance.jpg", "Step and ramp photos");
        await host.AddCommentAsync(ticket1.Id, ProjectItemType.Ticket, "Approved by accessibility officer", "officer");
        await host.AddCommentAsync(project.Id, ProjectItemType.Project, "Garden audit kickoff", "lead");
        await host.CreateTicketAsync(otherProject.Id, "Other accessibility item", tags: ["accessibility"]);

        var byAccessibility = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Query = "accessibility", PageSize = 10 });
        Assert.Equal(5, byAccessibility.TotalCount);
        Assert.Equal(
            [SearchEntityType.Project, SearchEntityType.Epic, SearchEntityType.Ticket, SearchEntityType.Comment, SearchEntityType.Context],
            byAccessibility.Items.Select(r => r.EntityType).OrderBy(t => t));
        Assert.All(byAccessibility.Items, result =>
        {
            Assert.Equal(project.Id, result.ProjectId);
            Assert.False(string.IsNullOrWhiteSpace(result.Title));
            Assert.False(string.IsNullOrWhiteSpace(result.Snippet));
            Assert.True(result.Score > 0);
        });

        var byRamp = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Query = "ramp", PageSize = 10 });
        Assert.Contains(byRamp.Items, r => r.EntityType == SearchEntityType.Epic && r.Id == epic.Id);
        Assert.Contains(byRamp.Items, r => r.EntityType == SearchEntityType.Ticket && r.Id == ticket2.Id);
        Assert.Contains(byRamp.Items, r => r.EntityType == SearchEntityType.Resource);

        var ticketsOnly = await host.Search.SearchAsync(new ProjectSearchRequest
        {
            ProjectId = project.Id,
            Query = "ramp",
            EntityTypes = [SearchEntityType.Ticket]
        });
        Assert.Equal(ticket2.Id, Assert.Single(ticketsOnly.Items).Id);

        var projectsOnly = await host.Search.SearchAsync(new ProjectSearchRequest
        {
            ProjectId = project.Id,
            Query = "accessibility",
            EntityTypes = [SearchEntityType.Project]
        });
        Assert.Equal(project.Id, Assert.Single(projectsOnly.Items).Id);

        var twoTypes = await host.Search.SearchAsync(new ProjectSearchRequest
        {
            ProjectId = project.Id,
            Query = "accessibility",
            EntityTypes = [SearchEntityType.Ticket, SearchEntityType.Context]
        });
        Assert.Equal(2, twoTypes.TotalCount);
        Assert.All(twoTypes.Items, r => Assert.Contains(r.EntityType, new[] { SearchEntityType.Ticket, SearchEntityType.Context }));

        var byStatus = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Status = "in-progress", PageSize = 10 });
        Assert.Equal(2, byStatus.TotalCount);
        Assert.Equal([SearchEntityType.Epic, SearchEntityType.Ticket], byStatus.Items.Select(r => r.EntityType).OrderBy(t => t));

        var byPriority = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Priority = Priority.High, PageSize = 10 });
        Assert.Equal(2, byPriority.TotalCount);
        Assert.All(byPriority.Items, r => Assert.Equal(Priority.High, r.Priority));

        var byTags = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Tags = ["accessibility"], PageSize = 10 });
        Assert.Equal(3, byTags.TotalCount);
        Assert.All(byTags.Items, r => Assert.Contains("accessibility", r.Tags));

        var byAuthor = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Query = "officer" });
        Assert.Equal(SearchEntityType.Comment, Assert.Single(byAuthor.Items).EntityType);

        var paged = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Query = "accessibility", Page = 1, PageSize = 2 });
        Assert.Equal(5, paged.TotalCount);
        Assert.Equal(2, paged.Items.Count);
        Assert.Equal(3, paged.TotalPages);
        Assert.True(paged.HasNextPage);
        var lastPage = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Query = "accessibility", Page = 3, PageSize = 2 });
        Assert.Single(lastPage.Items);
        Assert.False(lastPage.HasNextPage);

        var allProjects = await host.Search.SearchAsync(new ProjectSearchRequest { Query = "accessibility", PageSize = 20 });
        Assert.Equal(6, allProjects.TotalCount);
        Assert.Contains(allProjects.Items, r => r.ProjectId == otherProject.Id);

        var otherScoped = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = otherProject.Id, Query = "accessibility" });
        Assert.Equal("Other accessibility item", Assert.Single(otherScoped.Items).Title);
    }

    [Fact]
    public async Task UnifiedSearch_ValidatesPageProjectAndMissingMatches()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync("Searchable");

        var empty = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Query = "nothing-matches-this" });
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.TotalCount);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = "prj_missing", Query = "x" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Page = 0 }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, PageSize = 0 }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = "../bad" }));
        await Assert.ThrowsAsync<ArgumentNullException>(() => host.Search.SearchAsync(null!));
    }

    [Fact]
    public async Task Activity_RecordsAllMajorOperations()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync("Activity Project");
        await host.Projects.UpdateProjectAsync(new UpdateProjectRequest { ProjectId = project.Id, Description = "Updated" });
        var epic = await host.CreateEpicAsync(project.Id, "Epic");
        await host.Epics.UpdateAsync(new UpdateEpicRequest { EpicId = epic.Id, Title = "Epic renamed" });
        var ticket = await host.CreateTicketAsync(project.Id, "Ticket", epicId: epic.Id);
        await host.Tickets.UpdateAsync(new UpdateTicketRequest { TicketId = ticket.Id, Priority = Priority.High, Assignee = "Alex", Description = "Details" });
        var subtask = await host.Tickets.CreateSubtaskAsync(ticket.Id, new CreateTicketRequest { Title = "Subtask" });
        var dependency = await host.CreateTicketAsync(project.Id, "Prerequisite");
        await host.Tickets.AddDependencyAsync(ticket.Id, dependency.Id);
        await host.Tickets.RemoveDependencyAsync(ticket.Id, dependency.Id);
        await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.InProgress);
        await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Completed);

        var context = await host.AddContextAsync(ticket.Id, "Finding", "Details");
        await host.Context.UpdateAsync(new UpdateTicketContextRequest { ContextId = context.Id, Content = "More details" });
        await host.Context.DeleteAsync(context.Id);

        var comment = await host.AddCommentAsync(ticket.Id, ProjectItemType.Ticket, "Comment");
        await host.Comments.UpdateAsync(new UpdateCommentRequest { CommentId = comment.Id, Content = "Updated comment" });
        await host.Comments.DeleteAsync(comment.Id);

        var message = await host.AddStatusAsync("lead", "Status update", ticketId: ticket.Id);
        await host.StatusMessages.UpdateAsync(new UpdateStatusMessageRequest { MessageId = message.Id, Status = StatusMessageStatuses.Completed });
        await host.StatusMessages.DeleteAsync(message.Id);

        var resource = await host.AssociateResourceAsync(ticket.Id, "Doc", "document");
        await host.Resources.UpdateAsync(new UpdateResourceRequest { ResourceId = resource.Id, Name = "Renamed doc" });
        await host.Resources.RemoveAsync(resource.Id);

        await host.Projects.ArchiveProjectAsync(project.Id);

        var entries = await host.Activity.GetByProjectAsync(project.Id);
        var types = entries.Select(e => e.ActivityType).ToHashSet();
        var expected = new[]
        {
            ActivityTypes.ProjectCreated, ActivityTypes.ProjectUpdated, ActivityTypes.ProjectArchived,
            ActivityTypes.EpicCreated, ActivityTypes.EpicUpdated,
            ActivityTypes.TicketCreated, ActivityTypes.TicketUpdated, ActivityTypes.TicketPriorityChanged,
            ActivityTypes.TicketAssigned, ActivityTypes.TicketSubtaskCreated, ActivityTypes.TicketDependencyAdded,
            ActivityTypes.TicketDependencyRemoved, ActivityTypes.TicketStatusChanged, ActivityTypes.TicketCompleted,
            ActivityTypes.ContextAdded, ActivityTypes.ContextUpdated, ActivityTypes.ContextRemoved,
            ActivityTypes.CommentAdded, ActivityTypes.CommentUpdated, ActivityTypes.CommentRemoved,
            ActivityTypes.StatusMessageCreated, ActivityTypes.StatusMessageUpdated, ActivityTypes.StatusMessageRemoved,
            ActivityTypes.ResourceAssociated, ActivityTypes.ResourceUpdated, ActivityTypes.ResourceRemoved
        };
        foreach (var type in expected)
        {
            Assert.Contains(type, types);
        }

        Assert.All(entries, entry =>
        {
            Assert.StartsWith("act_", entry.Id);
            Assert.Equal(project.Id, entry.ProjectId);
            Assert.False(string.IsNullOrWhiteSpace(entry.Description));
            Assert.False(string.IsNullOrWhiteSpace(entry.Author));
        });
        Assert.All(entries, entry => Assert.NotEqual(default, entry.CreatedAt));

        var subtaskActivity = await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket);
        Assert.Contains(subtaskActivity, e => e.ActivityType == ActivityTypes.TicketSubtaskCreated && e.Metadata["subtaskId"].GetString() == subtask.Id);
    }

    [Fact]
    public async Task Activity_IsAppendOnlyAndSurvivesEntityChangesAndDeletion()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id, "Audited ticket");
        var created = Assert.Single(await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket), e => e.ActivityType == ActivityTypes.TicketCreated);
        var snapshot = created.Description;
        var createdTime = created.CreatedAt;

        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.Tickets.UpdateAsync(new UpdateTicketRequest { TicketId = ticket.Id, Title = "Audited ticket renamed" });
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Open);
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.Tickets.DeleteAsync(ticket.Id);

        var entries = await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket);
        var original = entries.Single(e => e.Id == created.Id);
        Assert.Equal(snapshot, original.Description);
        Assert.Equal(createdTime, original.CreatedAt);
        Assert.Contains(entries, e => e.ActivityType == ActivityTypes.TicketUpdated);
        Assert.Contains(entries, e => e.ActivityType == ActivityTypes.TicketStatusChanged);
        Assert.Contains(entries, e => e.ActivityType == ActivityTypes.TicketDeleted);

        var methods = typeof(Abstractions.IActivityService).GetMethods();
        Assert.DoesNotContain(methods, method => method.Name is "UpdateAsync" or "DeleteAsync");
    }

    [Fact]
    public async Task Activity_QuerySupportsFiltersDatesAuthorTargetsAndPagination()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var otherProject = await host.CreateProjectAsync("Other");
        var ticket = await host.CreateTicketAsync(project.Id, "Ticket A");
        var ticketB = await host.CreateTicketAsync(project.Id, "Ticket B");
        var epic = await host.CreateEpicAsync(project.Id, "Epic");

        var t0 = host.Time.GetUtcNow();
        host.Time.Advance(TimeSpan.FromMinutes(1));
        var manual = await host.Activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = project.Id,
            TargetId = ticketB.Id,
            TargetType = ProjectItemType.Ticket,
            ActivityType = "manual.note",
            Description = "Manual audit note",
            Author = "auditor",
            Metadata = new System.Collections.Generic.Dictionary<string, System.Text.Json.JsonElement> { ["source"] = System.Text.Json.JsonSerializer.SerializeToElement("test") }
        });
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.Activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = otherProject.Id,
            TargetId = otherProject.Id,
            TargetType = ProjectItemType.Project,
            ActivityType = "manual.note",
            Description = "Other project note",
            Author = "auditor"
        });

        var byProject = await host.Activity.QueryAsync(new ActivityQuery { ProjectId = project.Id, PageSize = 100 });
        Assert.All(byProject.Items, e => Assert.Equal(project.Id, e.ProjectId));
        Assert.Contains(byProject.Items, e => e.Id == manual.Id);

        var byTarget = await host.Activity.QueryAsync(new ActivityQuery { TargetId = ticketB.Id, TargetType = ProjectItemType.Ticket });
        Assert.Equal(["manual.note", ActivityTypes.TicketCreated], byTarget.Items.Select(e => e.ActivityType));
        Assert.All(byTarget.Items, e => Assert.Equal(ticketB.Id, e.TargetId));

        var byEpicTarget = await host.Activity.QueryAsync(new ActivityQuery { TargetId = epic.Id, TargetType = ProjectItemType.Epic });
        Assert.Equal(ActivityTypes.EpicCreated, Assert.Single(byEpicTarget.Items).ActivityType);

        var byType = await host.Activity.QueryAsync(new ActivityQuery { ProjectId = project.Id, ActivityTypes = ["manual.note"] });
        Assert.Equal(manual.Id, Assert.Single(byType.Items).Id);

        var byAuthor = await host.Activity.QueryAsync(new ActivityQuery { Author = "auditor" });
        Assert.Equal(2, byAuthor.TotalCount);

        var from = t0.AddSeconds(30);
        var to = t0.AddSeconds(90);
        var byDate = await host.Activity.QueryAsync(new ActivityQuery { ProjectId = project.Id, From = from, To = to });
        Assert.Equal(manual.Id, Assert.Single(byDate.Items).Id);

        var paged = await host.Activity.QueryAsync(new ActivityQuery { ProjectId = project.Id, Page = 1, PageSize = 2 });
        Assert.Equal(2, paged.Items.Count);
        Assert.Equal(paged.TotalCount, byProject.TotalCount);
        Assert.True(paged.TotalCount >= 5);
        Assert.Equal(manual.Id, (await host.Activity.GetAsync(manual.Id))!.Id);
        Assert.Null(await host.Activity.GetAsync("act_missing"));
    }

    [Fact]
    public async Task Activity_ValidatesManualRecordsAndQueries()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = "prj_missing", TargetId = ticket.Id, ActivityType = "manual", Description = "x"
        }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = project.Id, TargetId = " ", ActivityType = "manual", Description = "x"
        }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = project.Id, TargetId = ticket.Id, ActivityType = " ", Description = "x"
        }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Activity.RecordAsync(new CreateActivityRequest
        {
            ProjectId = project.Id, TargetId = ticket.Id, ActivityType = "manual", Description = " "
        }));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Activity.GetByProjectAsync("prj_missing"));
        await Assert.ThrowsAsync<ValidationException>(() => host.Activity.GetByTargetAsync(""));
        await Assert.ThrowsAsync<ValidationException>(() => host.Activity.QueryAsync(new ActivityQuery { Page = 0 }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Activity.QueryAsync(new ActivityQuery { ProjectId = "prj_missing" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Activity.QueryAsync(new ActivityQuery
        {
            ProjectId = project.Id,
            From = DateTimeOffset.UtcNow,
            To = DateTimeOffset.UtcNow.AddHours(-1)
        }));
    }
}
