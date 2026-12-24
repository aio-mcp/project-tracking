using System.Text.Json;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Sdk.Tests;

public class CommentStatusResourceTests
{
    [Fact]
    public async Task Comments_CrudOnProjectEpicAndTicket_WithOrderedHistoryAndActivity()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var epic = await host.CreateEpicAsync(project.Id, "Epic");
        var ticket = await host.CreateTicketAsync(project.Id, "Ticket", epicId: epic.Id);

        var projectComment = await host.AddCommentAsync(project.Id, ProjectItemType.Project, "Project kickoff", "human");
        host.Time.Advance(TimeSpan.FromMinutes(1));
        var epicComment = await host.AddCommentAsync(epic.Id, ProjectItemType.Epic, "Epic note", "human");
        host.Time.Advance(TimeSpan.FromMinutes(1));
        var ticketComment = await host.Comments.CreateAsync(new CreateCommentRequest
        {
            TargetId = ticket.Id,
            TargetType = ProjectItemType.Ticket,
            Author = "ai-agent",
            Content = "  First ticket comment  ",
            Metadata = new Dictionary<string, JsonElement> { ["model"] = JsonSerializer.SerializeToElement("assistant") }
        });
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.AddCommentAsync(ticket.Id, ProjectItemType.Ticket, "Second ticket comment", "human");

        Assert.StartsWith("cmt_", ticketComment.Id);
        Assert.Equal("First ticket comment", ticketComment.Content);
        Assert.Equal("assistant", ticketComment.Metadata["model"].GetString());
        Assert.Equal(host.Time.GetUtcNow().AddMinutes(-1), ticketComment.CreatedAt);

        Assert.Equal(projectComment.Id, Assert.Single(await host.Comments.GetByTargetAsync(project.Id, ProjectItemType.Project)).Id);
        Assert.Equal(epicComment.Id, Assert.Single(await host.Comments.GetByTargetAsync(epic.Id, ProjectItemType.Epic)).Id);
        var ticketComments = await host.Comments.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket);
        Assert.Equal(["First ticket comment", "Second ticket comment"], ticketComments.Select(c => c.Content));

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var edited = await host.Comments.UpdateAsync(new UpdateCommentRequest
        {
            CommentId = ticketComment.Id,
            Content = "Edited ticket comment",
            Metadata = new Dictionary<string, JsonElement> { ["edited"] = JsonSerializer.SerializeToElement(true) }
        });
        Assert.Equal("Edited ticket comment", edited.Content);
        Assert.Equal(ticketComment.CreatedAt, edited.CreatedAt);
        Assert.Equal(host.Time.GetUtcNow(), edited.UpdatedAt);
        Assert.True(edited.Metadata["edited"].GetBoolean());

        var unchanged = await host.Comments.UpdateAsync(new UpdateCommentRequest { CommentId = ticketComment.Id, Content = edited.Content });
        Assert.Equal(edited, unchanged);

        var activity = await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket);
        Assert.Equal(2, activity.Count(a => a.ActivityType == ActivityTypes.CommentAdded));
        Assert.Single(activity, a => a.ActivityType == ActivityTypes.CommentUpdated);
        Assert.Equal("ai-agent", activity.Single(a => a.ActivityType == ActivityTypes.CommentAdded && a.Metadata["commentId"].GetString() == ticketComment.Id).Author);

        await host.Comments.DeleteAsync(ticketComment.Id);
        Assert.Equal("Second ticket comment", Assert.Single(await host.Comments.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket)).Content);
        Assert.Contains(await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket), a => a.ActivityType == ActivityTypes.CommentRemoved);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Comments.DeleteAsync(ticketComment.Id));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Comments.UpdateAsync(new UpdateCommentRequest { CommentId = "cmt_missing", Content = "x" }));
    }

    [Fact]
    public async Task Comments_ValidateTargetsAuthorsAndContent()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.AddCommentAsync("tkt_missing", ProjectItemType.Ticket, "content"));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.AddCommentAsync("epc_missing", ProjectItemType.Epic, "content"));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.AddCommentAsync("prj_missing", ProjectItemType.Project, "content"));
        await Assert.ThrowsAsync<ValidationException>(() => host.Comments.CreateAsync(new CreateCommentRequest { TargetId = ticket.Id, TargetType = ProjectItemType.Ticket, Author = " ", Content = "x" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Comments.CreateAsync(new CreateCommentRequest { TargetId = ticket.Id, TargetType = ProjectItemType.Ticket, Author = "a", Content = " " }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Comments.CreateAsync(new CreateCommentRequest { TargetId = ticket.Id, TargetType = (ProjectItemType)42, Author = "a", Content = "x" }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Comments.UpdateAsync(new UpdateCommentRequest { CommentId = "cmt_missing", Content = " " }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Comments.GetByTargetAsync("tkt_missing", ProjectItemType.Ticket));
        await Assert.ThrowsAsync<ValidationException>(() => host.Comments.GetByTargetAsync(ticket.Id, (ProjectItemType)42));
    }

    [Fact]
    public async Task StatusMessages_ProjectAndTicketScopedCrud()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync("Status Project");
        var ticket = await host.CreateTicketAsync(project.Id, "Ticket");

        var projectMessage = await host.StatusMessages.CreateAsync(new CreateStatusMessageRequest
        {
            ProjectId = project.Id,
            Author = "lead",
            Message = "Kickoff complete",
            Metadata = new Dictionary<string, JsonElement> { ["phase"] = JsonSerializer.SerializeToElement(1) }
        });
        Assert.StartsWith("msg_", projectMessage.Id);
        Assert.Equal(project.Id, projectMessage.ProjectId);
        Assert.Null(projectMessage.TicketId);
        Assert.Equal(StatusMessageStatuses.Update, projectMessage.Status);
        Assert.Equal(projectMessage.CreatedAt, projectMessage.UpdatedAt);
        Assert.Equal(1, projectMessage.Metadata["phase"].GetInt32());

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var ticketMessage = await host.StatusMessages.CreateAsync(new CreateStatusMessageRequest
        {
            TicketId = ticket.Id,
            Author = "ai",
            Message = "Awaiting approval",
            Status = StatusMessageStatuses.AwaitingApproval
        });
        Assert.Equal(project.Id, ticketMessage.ProjectId);
        Assert.Equal(ticket.Id, ticketMessage.TicketId);
        Assert.Equal(StatusMessageStatuses.AwaitingApproval, ticketMessage.Status);

        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.StatusMessages.CreateAsync(new CreateStatusMessageRequest
        {
            ProjectId = project.Id,
            TicketId = ticket.Id,
            Author = "lead",
            Message = "Blocked on external review",
            Status = StatusMessageStatuses.Blocked
        });

        var byProject = await host.StatusMessages.GetByProjectAsync(project.Id);
        Assert.Equal(3, byProject.Count);
        Assert.Equal("Blocked on external review", byProject[0].Message);
        Assert.Equal("Awaiting approval", byProject[1].Message);
        Assert.Equal("Kickoff complete", byProject[2].Message);

        var byTicket = await host.StatusMessages.GetByTicketAsync(ticket.Id);
        Assert.Equal(2, byTicket.Count);
        Assert.All(byTicket, message => Assert.Equal(ticket.Id, message.TicketId));

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var updated = await host.StatusMessages.UpdateAsync(new UpdateStatusMessageRequest
        {
            MessageId = projectMessage.Id,
            Message = "Kickoff and planning complete",
            Status = StatusMessageStatuses.Completed,
            Author = "new-lead",
            Metadata = new Dictionary<string, JsonElement> { ["phase"] = JsonSerializer.SerializeToElement(2) }
        });
        Assert.Equal("Kickoff and planning complete", updated.Message);
        Assert.Equal(StatusMessageStatuses.Completed, updated.Status);
        Assert.Equal("new-lead", updated.Author);
        Assert.Equal(host.Time.GetUtcNow(), updated.UpdatedAt);
        Assert.Equal(projectMessage.CreatedAt, updated.CreatedAt);
        Assert.Equal(2, updated.Metadata["phase"].GetInt32());

        var unchanged = await host.StatusMessages.UpdateAsync(new UpdateStatusMessageRequest { MessageId = updated.Id, Message = updated.Message });
        Assert.Equal(updated, unchanged);

        var activity = await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket);
        Assert.Equal(2, activity.Count(a => a.ActivityType == ActivityTypes.StatusMessageCreated));
        var projectActivity = await host.Activity.GetByTargetAsync(project.Id, ProjectItemType.Project);
        Assert.Contains(projectActivity, a => a.ActivityType == ActivityTypes.StatusMessageCreated);
        Assert.Contains(projectActivity, a => a.ActivityType == ActivityTypes.StatusMessageUpdated);

        await host.StatusMessages.DeleteAsync(ticketMessage.Id);
        Assert.Single(await host.StatusMessages.GetByTicketAsync(ticket.Id));
        Assert.Contains(await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket), a => a.ActivityType == ActivityTypes.StatusMessageRemoved);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.StatusMessages.DeleteAsync(ticketMessage.Id));
    }

    [Fact]
    public async Task StatusMessages_ValidateScopeAndReferences()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var otherProject = await host.CreateProjectAsync("Other");
        var ticket = await host.CreateTicketAsync(project.Id);

        await Assert.ThrowsAsync<ValidationException>(() => host.StatusMessages.CreateAsync(new CreateStatusMessageRequest { Author = "a", Message = "m" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.StatusMessages.CreateAsync(new CreateStatusMessageRequest { ProjectId = project.Id, Author = " ", Message = "m" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.StatusMessages.CreateAsync(new CreateStatusMessageRequest { ProjectId = project.Id, Author = "a", Message = " " }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.StatusMessages.CreateAsync(new CreateStatusMessageRequest { TicketId = "tkt_missing", Author = "a", Message = "m" }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.StatusMessages.CreateAsync(new CreateStatusMessageRequest { ProjectId = "prj_missing", Author = "a", Message = "m" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.StatusMessages.CreateAsync(new CreateStatusMessageRequest { ProjectId = otherProject.Id, TicketId = ticket.Id, Author = "a", Message = "m" }));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.StatusMessages.GetByProjectAsync("prj_missing"));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.StatusMessages.GetByTicketAsync("tkt_missing"));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.StatusMessages.UpdateAsync(new UpdateStatusMessageRequest { MessageId = "msg_missing", Message = "x" }));
    }

    [Fact]
    public async Task Resources_AssociateUpdateListClearAndRemove()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id, "Ticket");
        var otherTicket = await host.CreateTicketAsync(project.Id, "Other ticket");

        var resource = await host.Resources.AssociateAsync(new AssociateResourceRequest
        {
            TicketId = ticket.Id,
            ResourceType = "measurement-record",
            Name = "Soil moisture log",
            Uri = "data/moisture.csv",
            Description = "Sensor export",
            Metadata = new Dictionary<string, JsonElement> { ["instrument"] = JsonSerializer.SerializeToElement("S2") },
            Author = "field-team"
        });

        Assert.StartsWith("res_", resource.Id);
        Assert.Equal(ticket.Id, resource.TicketId);
        Assert.Equal("measurement-record", resource.ResourceType);
        Assert.Equal("Soil moisture log", resource.Name);
        Assert.Equal("data/moisture.csv", resource.Uri);
        Assert.Equal("Sensor export", resource.Description);
        Assert.Equal(host.Time.GetUtcNow(), resource.CreatedAt);
        Assert.Equal(resource.CreatedAt, resource.UpdatedAt);
        Assert.Equal("S2", resource.Metadata["instrument"].GetString());

        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.AssociateResourceAsync(ticket.Id, "Photo", "image", "photos/site.jpg", "Site photo");
        await host.AssociateResourceAsync(otherTicket.Id, "Report", "report");

        var list = await host.Resources.GetByTicketAsync(ticket.Id);
        Assert.Equal(["Soil moisture log", "Photo"], list.Select(r => r.Name));
        Assert.Equal(resource, await host.Resources.GetAsync(resource.Id));
        Assert.Null(await host.Resources.GetAsync("res_missing"));

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var updated = await host.Resources.UpdateAsync(new UpdateResourceRequest
        {
            ResourceId = resource.Id,
            ResourceType = "dataset",
            Name = "Soil moisture dataset",
            Uri = "https://data.example/moisture.csv",
            Description = "Updated export",
            Metadata = new Dictionary<string, JsonElement> { ["instrument"] = JsonSerializer.SerializeToElement("S2"), ["rows"] = JsonSerializer.SerializeToElement(240) },
            Author = "analyst"
        });
        Assert.Equal("dataset", updated.ResourceType);
        Assert.Equal("Soil moisture dataset", updated.Name);
        Assert.Equal("https://data.example/moisture.csv", updated.Uri);
        Assert.Equal("Updated export", updated.Description);
        Assert.Equal(240, updated.Metadata["rows"].GetInt32());
        Assert.Equal(host.Time.GetUtcNow(), updated.UpdatedAt);
        Assert.Equal(resource.CreatedAt, updated.CreatedAt);

        var noChange = await host.Resources.UpdateAsync(new UpdateResourceRequest { ResourceId = updated.Id, Name = updated.Name });
        Assert.Equal(updated, noChange);

        var cleared = await host.Resources.UpdateAsync(new UpdateResourceRequest { ResourceId = resource.Id, ClearUri = true, ClearDescription = true });
        Assert.Null(cleared.Uri);
        Assert.Null(cleared.Description);

        var activity = await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket);
        Assert.Single(activity, a => a.ActivityType == ActivityTypes.ResourceAssociated && a.Metadata["resourceId"].GetString() == resource.Id);
        Assert.True(activity.Count(a => a.ActivityType == ActivityTypes.ResourceUpdated) >= 2);
        Assert.Equal("field-team", activity.First(a => a.ActivityType == ActivityTypes.ResourceAssociated && a.Metadata["resourceId"].GetString() == resource.Id).Author);

        await host.Resources.RemoveAsync(resource.Id);
        Assert.Null(await host.Resources.GetAsync(resource.Id));
        Assert.Equal("Photo", Assert.Single(await host.Resources.GetByTicketAsync(ticket.Id)).Name);
        Assert.Contains(await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket), a => a.ActivityType == ActivityTypes.ResourceRemoved);
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Resources.RemoveAsync(resource.Id));
    }

    [Fact]
    public async Task Resources_ValidateArgumentsConflictsAndReferences()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.AssociateResourceAsync("tkt_missing"));
        await Assert.ThrowsAsync<ValidationException>(() => host.Resources.AssociateAsync(new AssociateResourceRequest { TicketId = ticket.Id, ResourceType = " ", Name = "N" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Resources.AssociateAsync(new AssociateResourceRequest { TicketId = ticket.Id, ResourceType = "doc", Name = " " }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Resources.AssociateAsync(new AssociateResourceRequest { TicketId = ticket.Id, ResourceType = "doc", Name = "N", Uri = " " }));

        var resource = await host.AssociateResourceAsync(ticket.Id, "Doc", "document", "docs/a.md", "desc");
        await Assert.ThrowsAsync<ValidationException>(() => host.Resources.UpdateAsync(new UpdateResourceRequest { ResourceId = resource.Id, ClearUri = true, Uri = "x" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Resources.UpdateAsync(new UpdateResourceRequest { ResourceId = resource.Id, ClearDescription = true, Description = "x" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Resources.UpdateAsync(new UpdateResourceRequest { ResourceId = resource.Id, Name = " " }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Resources.UpdateAsync(new UpdateResourceRequest { ResourceId = "res_missing", Name = "x" }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Resources.GetByTicketAsync("tkt_missing"));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Resources.RemoveAsync("res_missing"));
        await Assert.ThrowsAsync<ValidationException>(() => host.Resources.GetByTicketAsync("bad/id"));
    }
}
