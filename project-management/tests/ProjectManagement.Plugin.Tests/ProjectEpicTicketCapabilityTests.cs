using System.Text.Json.Nodes;
using ProjectManagement.Plugin.Capabilities;

namespace ProjectManagement.Plugin.Tests;

public class ProjectEpicTicketCapabilityTests
{
    [Fact]
    public async Task ProjectCapability_CompletesLifecycleAndValidatesInput()
    {
        using var host = new PluginTestHost();

        var created = (await host.InvokeAsync<ProjectCapability>(new
        {
            action = "create",
            name = "Capability Project",
            description = "Created through MCP adapter",
            tags = new[] { "alpha", "launch" },
            metadata = new Dictionary<string, object> { ["source"] = "test", ["rank"] = 1 },
            author = "planner"
        })).Ok();
        var project = created.Obj("project")!;
        var projectId = project.Text("id")!;
        Assert.StartsWith("prj_", projectId);
        Assert.Equal("Capability Project", project.Text("name"));
        Assert.Equal("active", project.Text("status"));
        Assert.Equal("planner", (await host.System.Activity.GetByProjectAsync(projectId)).Single(a => a.ActivityType == "project.created").Author);

        var got = (await host.InvokeAsync<ProjectCapability>(new { action = "get" })).Ok();
        Assert.Equal(projectId, got.Obj("project")!.Text("id"));

        var list = (await host.InvokeAsync<ProjectCapability>(new { action = "list", page = 1, pageSize = 1 })).Ok();
        Assert.Equal(projectId, list.Items("projects")![0]!["id"]!.GetValue<string>());
        Assert.Equal(1, list.Number("totalCount"));
        Assert.Equal(1, list.Number("totalPages"));
        Assert.Equal(1, list.Number("page"));
        Assert.Equal(1, list.Number("pageSize"));
        Assert.False(list.Flag("hasNextPage"));
        Assert.False(list.Flag("hasPreviousPage"));

        var updated = (await host.InvokeAsync<ProjectCapability>(new
        {
            action = "update",
            description = "Updated description",
            status = "on-hold",
            tags = Array.Empty<string>()
        })).Ok().Obj("project")!;
        Assert.Equal("Updated description", updated.Text("description"));
        Assert.Equal("onHold", updated.Text("status"));
        Assert.Empty(updated.Items("tags")!);

        var summary = (await host.InvokeAsync<ProjectCapability>(new { action = "summary", projectId })).Ok().Obj("summary")!;
        Assert.Equal(projectId, summary.Obj("project")!.Text("id"));
        Assert.Equal(0, summary.Number("ticketCount"));
        Assert.Equal(0, summary.Number("epicCount"));
        Assert.Equal(0, summary.Number("progressPercent"));
        Assert.NotNull(summary.Obj("ticketsByStatus"));

        var archived = (await host.InvokeAsync<ProjectCapability>(new { action = "archive" })).Ok().Obj("project")!;
        Assert.Equal("archived", archived.Text("status"));

        var deleted = (await host.InvokeAsync<ProjectCapability>(new { action = "delete", projectId })).Ok();
        Assert.True(deleted.Flag("deleted"));
        Assert.Equal(projectId, deleted.Text("projectId"));
        (await host.InvokeAsync<ProjectCapability>(new { action = "get", projectId })).Failed("not_found");
        (await host.InvokeAsync<ProjectCapability>(new { action = "archive", projectId })).Failed("not_found");
        (await host.InvokeAsync<ProjectCapability>(new { action = "delete", projectId })).Failed("not_found");

        (await host.InvokeAsync<ProjectCapability>(new { name = "no action" })).Failed("invalid_arguments");
        (await host.InvokeAsync<ProjectCapability>(new { action = "create" })).Failed("invalid_arguments");
        (await host.InvokeAsync<ProjectCapability>(new { action = "explode" })).Failed("invalid_arguments");
        (await host.InvokeAsync<ProjectCapability>(new { action = "create", name = new string('x', 300) })).Failed("validation_failed");
        (await host.InvokeAsync<ProjectCapability>(new { action = "create", name = "P", status = "not-a-status" })).Failed("invalid_arguments");
        (await host.InvokeAsync<ProjectCapability>(new { action = "list", page = 0 })).Failed("validation_failed");
        (await host.InvokeAsync<ProjectCapability>("{\"action\":\"get\",\"projectId\":123}")).Failed("invalid_arguments");
    }

    [Fact]
    public async Task EpicAndTicketCapabilities_SupportFullWorkflowAndErrors()
    {
        using var host = new PluginTestHost();
        var projectId = (await host.System.Projects.CreateProjectAsync(new Sdk.Contracts.CreateProjectRequest { Name = "Workflow" })).Id;

        var epic = (await host.InvokeAsync<EpicCapability>(new
        {
            action = "create",
            title = "Epic A",
            description = "Epic description",
            priority = "high",
            status = "open",
            tags = new[] { "phase-1", "delivery" },
            startDate = "2026-06-01T00:00:00Z",
            dueDate = "2026-06-30T00:00:00Z"
        })).Ok().Obj("epic")!;
        var epicId = epic.Text("id")!;
        Assert.StartsWith("epc_", epicId);
        Assert.Equal(projectId, epic.Text("projectId"));
        Assert.Equal("Epic A", epic.Text("title"));
        Assert.Equal("high", epic.Text("priority"));
        Assert.Equal("open", epic.Text("status"));

        var updatedEpic = (await host.InvokeAsync<EpicCapability>(new
        {
            action = "update",
            epicId,
            title = "Epic A revised",
            status = "inProgress",
            clearDueDate = true
        })).Ok().Obj("epic")!;
        Assert.Equal("Epic A revised", updatedEpic.Text("title"));
        Assert.Equal("inProgress", updatedEpic.Text("status"));
        Assert.Null(updatedEpic["dueDate"]);

        var epicGot = (await host.InvokeAsync<EpicCapability>(new { action = "get", epicId })).Ok().Obj("epic")!;
        Assert.Equal("Epic A revised", epicGot.Text("title"));

        var epicList = (await host.InvokeAsync<EpicCapability>(new { action = "list", status = "in-progress", tags = new[] { "delivery" }, text = "revised" })).Ok();
        Assert.Equal(1, epicList.Number("totalCount"));
        Assert.Equal(epicId, epicList.Items("epics")!.Single()!["id"]!.GetValue<string>());
        Assert.Equal(0, (await host.InvokeAsync<EpicCapability>(new { action = "progress", epicId })).Ok().Obj("progress")!.Number("progressPercent"));

        var ticket1 = (await host.InvokeAsync<TicketCapability>(new
        {
            action = "create",
            title = "Ticket 1",
            description = "First ticket",
            epicId,
            type = "Research",
            priority = "high",
            status = "inProgress",
            assignee = "Alex",
            tags = new[] { "t1", "alpha" },
            metadata = new Dictionary<string, object> { ["custom"] = "value" }
        })).Ok().Obj("ticket")!;
        var ticket1Id = ticket1.Text("id")!;
        Assert.StartsWith("tkt_", ticket1Id);
        Assert.Equal(projectId, ticket1.Text("projectId"));
        Assert.Equal(epicId, ticket1.Text("epicId"));
        Assert.Equal("Research", ticket1.Text("type"));
        Assert.Equal("inProgress", ticket1.Text("status"));
        Assert.NotNull(ticket1["startedAt"]);

        var ticket2 = (await host.InvokeAsync<TicketCapability>(new { action = "create", title = "Ticket 2" })).Ok().Obj("ticket")!;
        var ticket2Id = ticket2.Text("id")!;
        Assert.Equal(projectId, ticket2.Text("projectId"));
        Assert.Equal("Task", ticket2.Text("type"));
        Assert.Equal("backlog", ticket2.Text("status"));
        Assert.Equal("normal", ticket2.Text("priority"));

        var subtask = (await host.InvokeAsync<TicketCapability>(new
        {
            action = "create-subtask",
            parentTicketId = ticket1Id,
            title = "Subtask 1",
            status = "completed"
        })).Ok().Obj("ticket")!;
        var subtaskId = subtask.Text("id")!;
        Assert.Equal(ticket1Id, subtask.Text("parentTicketId"));
        Assert.Equal(projectId, subtask.Text("projectId"));
        Assert.Equal(epicId, subtask.Text("epicId"));
        Assert.Equal("completed", subtask.Text("status"));

        var subtasks = (await host.InvokeAsync<TicketCapability>(new { action = "get-subtasks", ticketId = ticket1Id })).Ok();
        Assert.Equal(1, subtasks.Number("count"));
        Assert.Equal(subtaskId, subtasks.Items("subtasks")!.Single()!["id"]!.GetValue<string>());

        var dependency = (await host.InvokeAsync<TicketCapability>(new { action = "add-dependency", ticketId = ticket2Id, dependencyTicketId = ticket1Id })).Ok().Obj("ticket")!;
        Assert.Equal(ticket1Id, Assert.Single(dependency.Items("dependencies")!)!.GetValue<string>());
        var removedDependency = (await host.InvokeAsync<TicketCapability>(new { action = "remove-dependency", ticketId = ticket2Id, dependencyTicketId = ticket1Id })).Ok().Obj("ticket")!;
        Assert.Empty(removedDependency.Items("dependencies")!);
        (await host.InvokeAsync<TicketCapability>(new { action = "add-dependency", ticketId = ticket2Id, dependencyTicketId = ticket2Id })).Failed("validation_failed");
        (await host.InvokeAsync<TicketCapability>(new { action = "add-dependency", ticketId = ticket2Id, dependencyTicketId = "tkt_missing" })).Failed("not_found");

        var updatedTicket = (await host.InvokeAsync<TicketCapability>(new
        {
            action = "update",
            ticketId = ticket2Id,
            title = "Ticket 2 revised",
            assignee = "Dana",
            priority = "critical",
            dueDate = "2026-07-01T00:00:00Z",
            tags = new[] { "t2", "new" }
        })).Ok().Obj("ticket")!;
        Assert.Equal("Ticket 2 revised", updatedTicket.Text("title"));
        Assert.Equal("Dana", updatedTicket.Text("assignee"));
        Assert.Equal("critical", updatedTicket.Text("priority"));
        Assert.NotNull(updatedTicket["dueDate"]);
        Assert.Equal(["t2", "new"], updatedTicket.Items("tags")!.Select(node => node!.GetValue<string>()));

        var cleared = (await host.InvokeAsync<TicketCapability>(new { action = "update", ticketId = ticket2Id, clearAssignee = true, clearDueDate = true })).Ok().Obj("ticket")!;
        Assert.Null(cleared["assignee"]);
        Assert.Null(cleared["dueDate"]);

        var completed = (await host.InvokeAsync<TicketCapability>(new { action = "change-status", ticketId = ticket2Id, status = "completed" })).Ok().Obj("ticket")!;
        Assert.Equal("completed", completed.Text("status"));
        Assert.NotNull(completed["completedAt"]);

        var completedList = (await host.InvokeAsync<TicketCapability>(new { action = "list", status = "completed", pageSize = 10 })).Ok();
        Assert.Equal(2, completedList.Number("totalCount"));
        Assert.Equal(2, completedList.Items("tickets")!.Count);

        var byType = (await host.InvokeAsync<TicketCapability>(new { action = "list", type = "research" })).Ok();
        Assert.Equal(ticket1Id, byType.Items("tickets")!.Single()!["id"]!.GetValue<string>());

        var byEpic = (await host.InvokeAsync<TicketCapability>(new { action = "list", epicId })).Ok();
        Assert.Equal(2, byEpic.Number("totalCount"));
        var bySubtaskParent = (await host.InvokeAsync<TicketCapability>(new { action = "list", parentTicketId = ticket1Id })).Ok();
        Assert.Equal(subtaskId, bySubtaskParent.Items("tickets")!.Single()!["id"]!.GetValue<string>());
        var topLevel = (await host.InvokeAsync<TicketCapability>(new { action = "list", topLevelOnly = true })).Ok();
        Assert.Equal(2, topLevel.Number("totalCount"));

        var paged = (await host.InvokeAsync<TicketCapability>(new { action = "list", page = 1, pageSize = 1 })).Ok();
        Assert.Single(paged.Items("tickets")!);
        Assert.Equal(3, paged.Number("totalCount"));
        Assert.Equal(3, paged.Number("totalPages"));
        Assert.True(paged.Flag("hasNextPage"));

        var gotTicket = (await host.InvokeAsync<TicketCapability>(new { action = "get", ticketId = ticket1Id })).Ok().Obj("ticket")!;
        Assert.Equal(ticket1Id, gotTicket.Text("id"));

        var overview = (await host.InvokeAsync<TicketCapability>(new { action = "overview", ticketId = ticket1Id })).Ok();
        Assert.Equal(ticket1Id, overview.Obj("ticket")!.Text("id"));
        Assert.Single(overview.Items("subtasks")!);
        Assert.Empty(overview.Items("context")!);
        Assert.Empty(overview.Items("comments")!);
        Assert.Empty(overview.Items("resources")!);
        Assert.Empty(overview.Items("statusMessages")!);
        Assert.NotEmpty(overview.Items("activity")!);

        var progress = (await host.InvokeAsync<EpicCapability>(new { action = "progress", epicId })).Ok().Obj("progress")!;
        Assert.Equal(2, progress.Number("ticketCount"));
        Assert.Equal(1, progress.Number("completedTicketCount"));
        Assert.Equal(50, progress.Number("progressPercent"));

        (await host.InvokeAsync<TicketCapability>(new { action = "delete", ticketId = ticket1Id })).Ok();
        (await host.InvokeAsync<TicketCapability>(new { action = "get", ticketId = ticket1Id })).Failed("not_found");
        (await host.InvokeAsync<TicketCapability>(new { action = "get", ticketId = subtaskId })).Failed("not_found");

        (await host.InvokeAsync<EpicCapability>(new { action = "delete", epicId })).Ok();
        (await host.InvokeAsync<EpicCapability>(new { action = "get", epicId })).Failed("not_found");
        (await host.InvokeAsync<EpicCapability>(new { action = "progress", epicId })).Failed("not_found");
        (await host.InvokeAsync<EpicCapability>(new { action = "create", title = "Missing project", projectId = "prj_missing" })).Failed("not_found");
        (await host.InvokeAsync<EpicCapability>(new { action = "create", title = "Bad status", status = "weird" })).Failed("invalid_arguments");
        (await host.InvokeAsync<EpicCapability>(new { action = "unknown" })).Failed("invalid_arguments");

        (await host.InvokeAsync<TicketCapability>(new { action = "create", title = "" })).Failed("invalid_arguments");
        (await host.InvokeAsync<TicketCapability>(new { action = "get" })).Failed("invalid_arguments");
        (await host.InvokeAsync<TicketCapability>(new { action = "create", title = "Bad status", status = "nope" })).Failed("invalid_arguments");
        (await host.InvokeAsync<TicketCapability>(new { action = "change-status", ticketId = ticket2Id, status = "nope" })).Failed("invalid_arguments");
        (await host.InvokeAsync<TicketCapability>(new { action = "create-subtask", title = "No parent" })).Failed("invalid_arguments");
        (await host.InvokeAsync<TicketCapability>(new { action = "create-subtask", parentTicketId = "tkt_missing", title = "Orphan" })).Failed("not_found");
        (await host.InvokeAsync<TicketCapability>(new { action = "unknown" })).Failed("invalid_arguments");
    }
}
