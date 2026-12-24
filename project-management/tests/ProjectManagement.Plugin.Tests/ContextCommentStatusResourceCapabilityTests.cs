using ProjectManagement.Plugin.Capabilities;
using ProjectManagement.Sdk.Contracts;

namespace ProjectManagement.Plugin.Tests;

public class ContextCommentStatusResourceCapabilityTests
{
    [Fact]
    public async Task ContextCapability_AddUpdateListSearchDeleteAndErrors()
    {
        using var host = new PluginTestHost();
        var project = await host.System.Projects.CreateProjectAsync(new CreateProjectRequest { Name = "Context Project" });
        var ticket = await host.System.Tickets.CreateAsync(new CreateTicketRequest { ProjectId = project.Id, Title = "Investigate" });

        var added = (await host.InvokeAsync<ContextCapability>(new
        {
            action = "add",
            ticketId = ticket.Id,
            type = "Research",
            title = "Finding one",
            content = "Original content about soil",
            source = "https://example.test/paper",
            createdBy = "analyst",
            importance = "high",
            tags = new[] { "soil", "baseline" },
            metadata = new Dictionary<string, object> { ["pages"] = 4 }
        })).Ok().Obj("context")!;
        var firstId = added.Text("id")!;
        Assert.StartsWith("ctx_", firstId);
        Assert.Equal("Research", added.Text("type"));
        Assert.Equal("high", added.Text("importance"));
        Assert.Equal("https://example.test/paper", added.Text("source"));
        Assert.Equal("analyst", added.Text("createdBy"));

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var second = (await host.InvokeAsync<ContextCapability>(new
        {
            action = "add",
            ticketId = ticket.Id,
            title = "Note two",
            content = "Minor detail",
            importance = "low"
        })).Ok().Obj("context")!;
        var secondId = second.Text("id")!;

        var updated = (await host.InvokeAsync<ContextCapability>(new
        {
            action = "update",
            contextId = firstId,
            content = "Updated content about irrigation",
            clearSource = true,
            importance = "critical",
            tags = new[] { "irrigation" },
            author = "reviewer"
        })).Ok().Obj("context")!;
        Assert.Equal("Updated content about irrigation", updated.Text("content"));
        Assert.Null(updated["source"]);
        Assert.Equal("critical", updated.Text("importance"));
        Assert.Equal("research", updated.Text("type")!.ToLowerInvariant());

        var got = (await host.InvokeAsync<ContextCapability>(new { action = "get", contextId = firstId })).Ok().Obj("context")!;
        Assert.Equal("Updated content about irrigation", got.Text("content"));

        var list = (await host.InvokeAsync<ContextCapability>(new { action = "list", ticketId = ticket.Id })).Ok();
        Assert.Equal(2, list.Number("count"));
        Assert.Equal(2, list.Items("context")!.Count);

        var search = (await host.InvokeAsync<ContextCapability>(new { action = "search", ticketId = ticket.Id, query = "irrigation" })).Ok();
        Assert.Equal(firstId, search.Items("context")!.Single()!["id"]!.GetValue<string>());
        var typeFiltered = (await host.InvokeAsync<ContextCapability>(new { action = "search", ticketId = ticket.Id, types = new[] { "research" } })).Ok();
        Assert.Equal(firstId, typeFiltered.Items("context")!.Single()!["id"]!.GetValue<string>());
        var limited = (await host.InvokeAsync<ContextCapability>(new { action = "search", ticketId = ticket.Id, limit = 1 })).Ok();
        Assert.Equal(firstId, limited.Items("context")!.Single()!["id"]!.GetValue<string>());
        Assert.Equal(1, limited.Number("count"));

        (await host.InvokeAsync<ContextCapability>(new { action = "delete", contextId = secondId })).Ok();
        (await host.InvokeAsync<ContextCapability>(new { action = "get", contextId = secondId })).Failed("not_found");
        (await host.InvokeAsync<ContextCapability>(new { action = "list", ticketId = ticket.Id })).Ok().Number("count");
        Assert.Equal(1, (await host.InvokeAsync<ContextCapability>(new { action = "list", ticketId = ticket.Id })).Ok().Number("count"));

        (await host.InvokeAsync<ContextCapability>(new { action = "add", ticketId = ticket.Id, title = "No content" })).Failed("invalid_arguments");
        (await host.InvokeAsync<ContextCapability>(new { action = "add", ticketId = "tkt_missing", title = "T", content = "C" })).Failed("not_found");
        (await host.InvokeAsync<ContextCapability>(new { action = "update", contextId = firstId, clearSource = true, source = "https://x" })).Failed("validation_failed");
        (await host.InvokeAsync<ContextCapability>(new { action = "update", contextId = "ctx_missing", title = "x" })).Failed("not_found");
        (await host.InvokeAsync<ContextCapability>(new { action = "get" })).Failed("invalid_arguments");
        (await host.InvokeAsync<ContextCapability>(new { action = "search", ticketId = ticket.Id, limit = 0 })).Failed("validation_failed");
        (await host.InvokeAsync<ContextCapability>(new { action = "unknown" })).Failed("invalid_arguments");
    }

    [Fact]
    public async Task CommentAndStatusCapabilities_CrudAndValidation()
    {
        using var host = new PluginTestHost();
        var project = await host.System.Projects.CreateProjectAsync(new CreateProjectRequest { Name = "Discussion Project" });
        var epic = await host.System.Epics.CreateAsync(new CreateEpicRequest { ProjectId = project.Id, Title = "Epic" });
        var ticket = await host.System.Tickets.CreateAsync(new CreateTicketRequest { ProjectId = project.Id, Title = "Ticket", EpicId = epic.Id });

        var ticketComment = (await host.InvokeAsync<CommentCapability>(new
        {
            action = "add",
            targetId = ticket.Id,
            targetType = "ticket",
            author = "ai-agent",
            content = "Initial comment"
        })).Ok().Obj("comment")!;
        var commentId = ticketComment.Text("id")!;
        Assert.Equal("ai-agent", ticketComment.Text("author"));

        (await host.InvokeAsync<CommentCapability>(new { action = "add", targetId = project.Id, targetType = "project", author = "human", content = "Project note" })).Ok();
        (await host.InvokeAsync<CommentCapability>(new { action = "add", targetId = epic.Id, targetType = "epic", author = "human", content = "Epic note" })).Ok();

        var edited = (await host.InvokeAsync<CommentCapability>(new { action = "update", commentId, content = "Edited comment" })).Ok().Obj("comment")!;
        Assert.Equal("Edited comment", edited.Text("content"));

        var ticketComments = (await host.InvokeAsync<CommentCapability>(new { action = "list", targetId = ticket.Id, targetType = "ticket" })).Ok();
        Assert.Equal(1, ticketComments.Number("count"));
        Assert.Equal("Edited comment", ticketComments.Items("comments")!.Single()!["content"]!.GetValue<string>());
        Assert.Equal(1, (await host.InvokeAsync<CommentCapability>(new { action = "list", targetId = project.Id, targetType = "project" })).Ok().Number("count"));
        Assert.Equal(1, (await host.InvokeAsync<CommentCapability>(new { action = "list", targetId = epic.Id, targetType = "epic" })).Ok().Number("count"));

        (await host.InvokeAsync<CommentCapability>(new { action = "delete", commentId })).Ok();
        Assert.Equal(0, (await host.InvokeAsync<CommentCapability>(new { action = "list", targetId = ticket.Id, targetType = "ticket" })).Ok().Number("count"));
        (await host.InvokeAsync<CommentCapability>(new { action = "delete", commentId })).Failed("not_found");
        (await host.InvokeAsync<CommentCapability>(new { action = "add", targetId = ticket.Id, targetType = "banana", author = "a", content = "x" })).Failed("invalid_arguments");
        (await host.InvokeAsync<CommentCapability>(new { action = "add", targetId = ticket.Id, targetType = "ticket", author = "a" })).Failed("invalid_arguments");
        (await host.InvokeAsync<CommentCapability>(new { action = "add", targetId = "tkt_missing", targetType = "ticket", author = "a", content = "x" })).Failed("not_found");
        (await host.InvokeAsync<CommentCapability>(new { action = "list", targetId = ticket.Id, targetType = "ticket" })).Ok();

        var projectMessage = (await host.InvokeAsync<StatusMessageCapability>(new
        {
            action = "create",
            author = "lead",
            message = "Kickoff complete",
            status = "on_hold"
        })).Ok().Obj("statusMessage")!;
        var projectMessageId = projectMessage.Text("id")!;
        Assert.Equal(project.Id, projectMessage.Text("projectId"));
        Assert.Equal("on_hold", projectMessage.Text("status"));

        var ticketMessage = (await host.InvokeAsync<StatusMessageCapability>(new
        {
            action = "create",
            ticketId = ticket.Id,
            author = "ai",
            message = "Awaiting approval",
            status = "awaiting_approval"
        })).Ok().Obj("statusMessage")!;
        Assert.Equal(project.Id, ticketMessage.Text("projectId"));
        Assert.Equal(ticket.Id, ticketMessage.Text("ticketId"));

        var updatedMessage = (await host.InvokeAsync<StatusMessageCapability>(new
        {
            action = "update",
            messageId = projectMessageId,
            message = "Kickoff and planning complete",
            status = "completed",
            author = "lead-2"
        })).Ok().Obj("statusMessage")!;
        Assert.Equal("Kickoff and planning complete", updatedMessage.Text("message"));
        Assert.Equal("completed", updatedMessage.Text("status"));
        Assert.Equal("lead-2", updatedMessage.Text("author"));

        var projectList = (await host.InvokeAsync<StatusMessageCapability>(new { action = "list" })).Ok();
        Assert.Equal(2, projectList.Number("count"));
        Assert.Equal(project.Id, projectList.Text("projectId"));
        var ticketList = (await host.InvokeAsync<StatusMessageCapability>(new { action = "list", ticketId = ticket.Id })).Ok();
        Assert.Equal(1, ticketList.Number("count"));
        Assert.Equal(ticket.Id, ticketList.Text("ticketId"));

        (await host.InvokeAsync<StatusMessageCapability>(new { action = "delete", messageId = projectMessageId })).Ok();
        Assert.Equal(1, (await host.InvokeAsync<StatusMessageCapability>(new { action = "list" })).Ok().Number("count"));
        (await host.InvokeAsync<StatusMessageCapability>(new { action = "delete", messageId = projectMessageId })).Failed("not_found");
        (await host.InvokeAsync<StatusMessageCapability>(new { action = "create", author = "a" })).Failed("invalid_arguments");
        (await host.InvokeAsync<StatusMessageCapability>(new { action = "create", ticketId = "tkt_missing", author = "a", message = "m" })).Failed("not_found");
        (await host.InvokeAsync<StatusMessageCapability>(new { action = "create", projectId = "prj_missing", author = "a", message = "m" })).Failed("not_found");
        (await host.InvokeAsync<StatusMessageCapability>(new { action = "update", messageId = "msg_missing", message = "x" })).Failed("not_found");
        (await host.InvokeAsync<StatusMessageCapability>(new { action = "unknown" })).Failed("invalid_arguments");
    }

    [Fact]
    public async Task ResourceCapability_AssociateUpdateClearRemoveGetListAndErrors()
    {
        using var host = new PluginTestHost();
        var project = await host.System.Projects.CreateProjectAsync(new CreateProjectRequest { Name = "Resource Project" });
        var ticket = await host.System.Tickets.CreateAsync(new CreateTicketRequest { ProjectId = project.Id, Title = "Ticket" });

        var associated = (await host.InvokeAsync<ResourceCapability>(new
        {
            action = "associate",
            ticketId = ticket.Id,
            resourceType = "document",
            name = "Plan document",
            uri = "docs/plan.pdf",
            description = "The plan",
            metadata = new Dictionary<string, object> { ["pages"] = 12 },
            author = "ai"
        })).Ok().Obj("resource")!;
        var resourceId = associated.Text("id")!;
        Assert.StartsWith("res_", resourceId);
        Assert.Equal("document", associated.Text("resourceType"));
        Assert.Equal("Plan document", associated.Text("name"));
        Assert.Equal("docs/plan.pdf", associated.Text("uri"));

        var measurement = (await host.InvokeAsync<ResourceCapability>(new
        {
            action = "associate",
            ticketId = ticket.Id,
            resourceType = "measurement",
            name = "Moisture reading",
            metadata = new Dictionary<string, object> { ["value"] = 14.2, ["unit"] = "%" }
        })).Ok().Obj("resource")!;
        var measurementId = measurement.Text("id")!;

        var list = (await host.InvokeAsync<ResourceCapability>(new { action = "list", ticketId = ticket.Id })).Ok();
        Assert.Equal(2, list.Number("count"));
        Assert.Equal(2, list.Items("resources")!.Count);

        var got = (await host.InvokeAsync<ResourceCapability>(new { action = "get", resourceId })).Ok().Obj("resource")!;
        Assert.Equal("Plan document", got.Text("name"));

        var updated = (await host.InvokeAsync<ResourceCapability>(new
        {
            action = "update",
            resourceId,
            name = "Plan v2",
            uri = "docs/plan-v2.pdf",
            description = "Updated plan",
            resourceType = "report",
            metadata = new Dictionary<string, object> { ["pages"] = 14 }
        })).Ok().Obj("resource")!;
        Assert.Equal("Plan v2", updated.Text("name"));
        Assert.Equal("docs/plan-v2.pdf", updated.Text("uri"));
        Assert.Equal("Updated plan", updated.Text("description"));
        Assert.Equal("report", updated.Text("resourceType"));

        var cleared = (await host.InvokeAsync<ResourceCapability>(new { action = "update", resourceId, clearUri = true, clearDescription = true })).Ok().Obj("resource")!;
        Assert.Null(cleared["uri"]);
        Assert.Null(cleared["description"]);

        (await host.InvokeAsync<ResourceCapability>(new { action = "remove", resourceId = measurementId })).Ok();
        (await host.InvokeAsync<ResourceCapability>(new { action = "get", resourceId = measurementId })).Failed("not_found");
        Assert.Equal(1, (await host.InvokeAsync<ResourceCapability>(new { action = "list", ticketId = ticket.Id })).Ok().Number("count"));

        (await host.InvokeAsync<ResourceCapability>(new { action = "associate", ticketId = ticket.Id, resourceType = "document" })).Failed("invalid_arguments");
        (await host.InvokeAsync<ResourceCapability>(new { action = "associate", ticketId = "tkt_missing", resourceType = "document", name = "N" })).Failed("not_found");
        (await host.InvokeAsync<ResourceCapability>(new { action = "associate", ticketId = ticket.Id, resourceType = "document", name = "N", uri = "https://x", description = "" })).Ok();
        (await host.InvokeAsync<ResourceCapability>(new { action = "update", resourceId, clearUri = true, uri = "x" })).Failed("validation_failed");
        (await host.InvokeAsync<ResourceCapability>(new { action = "update", resourceId = "res_missing", name = "x" })).Failed("not_found");
        (await host.InvokeAsync<ResourceCapability>(new { action = "remove", resourceId = "res_missing" })).Failed("not_found");
        (await host.InvokeAsync<ResourceCapability>(new { action = "get" })).Failed("invalid_arguments");
        (await host.InvokeAsync<ResourceCapability>(new { action = "unknown" })).Failed("invalid_arguments");
    }
}
