using System.Text.Json;
using System.Text.Json.Nodes;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Capabilities;
using ProjectManagement.Plugin.Infrastructure;

namespace ProjectManagement.Plugin.Tests;

public class EndToEndWorkflowTests
{
    [Fact]
    public async Task FullLifecycle_PersistsInSpecifiedLayout_AndIsRecoveredAfterServiceRecreation()
    {
        using var host = new PluginTestHost();

        var projectId = (await host.InvokeAsync<ProjectCapability>(new
        {
            action = "create",
            name = "Full Lifecycle Project",
            description = "End-to-end persistence test"
        })).Ok().Obj("project")!.Text("id")!;
        var epicId = (await host.InvokeAsync<EpicCapability>(new
        {
            action = "create",
            title = "Lifecycle Epic",
            priority = "high",
            status = "inProgress"
        })).Ok().Obj("epic")!.Text("id")!;
        var ticketId = (await host.InvokeAsync<TicketCapability>(new
        {
            action = "create",
            title = "Lifecycle Ticket",
            epicId,
            status = "inProgress",
            priority = "high",
            tags = new[] { "e2e" }
        })).Ok().Obj("ticket")!.Text("id")!;
        var contextId = (await host.InvokeAsync<ContextCapability>(new
        {
            action = "add",
            ticketId,
            type = "Research",
            title = "Initial finding",
            content = "Research revealed a key constraint.",
            importance = "high",
            createdBy = "researcher",
            tags = new[] { "finding" }
        })).Ok().Obj("context")!.Text("id")!;
        var subtaskId = (await host.InvokeAsync<TicketCapability>(new
        {
            action = "create-subtask",
            parentTicketId = ticketId,
            title = "Lifecycle Subtask",
            status = "completed"
        })).Ok().Obj("ticket")!.Text("id")!;
        var commentId = (await host.InvokeAsync<CommentCapability>(new
        {
            action = "add",
            targetId = ticketId,
            targetType = "ticket",
            author = "ai-agent",
            content = "Started work and recorded initial finding."
        })).Ok().Obj("comment")!.Text("id")!;
        var resourceId = (await host.InvokeAsync<ResourceCapability>(new
        {
            action = "associate",
            ticketId,
            resourceType = "document",
            name = "Research brief",
            uri = "docs/research-brief.md",
            description = "Brief supporting the finding"
        })).Ok().Obj("resource")!.Text("id")!;
        var statusId = (await host.InvokeAsync<StatusMessageCapability>(new
        {
            action = "create",
            ticketId,
            author = "ai-agent",
            message = "Research complete; implementation starting.",
            status = "in_progress"
        })).Ok().Obj("statusMessage")!.Text("id")!;
        var epic2 = (await host.InvokeAsync<EpicCapability>(new { action = "create", title = "Second epic" })).Ok().Obj("epic")!.Text("id")!;
        Assert.NotEqual(epicId, epic2);

        await host.InvokeAsync<TicketCapability>(new { action = "change-status", ticketId = subtaskId, status = "completed" });

        var beforeRecreation = (await host.InvokeAsync<TicketCapability>(new { action = "overview", ticketId })).Ok();
        Assert.Equal(ticketId, beforeRecreation.Obj("ticket")!.Text("id"));
        Assert.Equal("inProgress", beforeRecreation.Obj("ticket")!.Text("status"));
        Assert.Single(beforeRecreation.Items("subtasks")!);
        Assert.Single(beforeRecreation.Items("context")!);
        Assert.Single(beforeRecreation.Items("comments")!);
        Assert.Single(beforeRecreation.Items("resources")!);
        Assert.Single(beforeRecreation.Items("statusMessages")!);
        Assert.True(beforeRecreation.Items("activity")!.Count >= 6);

        var primaryPath = Path.Combine(host.StorageRoot, "project.json");
        Assert.True(File.Exists(primaryPath), "project.json must exist at .aio/project-tracking/project.json.");
        Assert.Equal(Path.Combine(host.ProjectRoot, ".aio", "project-tracking"), host.StorageRoot);
        Assert.True(File.Exists(Path.Combine(host.StorageRoot, "epics", $"{epicId}.json")));
        Assert.True(File.Exists(Path.Combine(host.StorageRoot, "epics", $"{epic2}.json")));
        Assert.True(File.Exists(Path.Combine(host.StorageRoot, "tickets", $"{ticketId}.json")));
        Assert.True(File.Exists(Path.Combine(host.StorageRoot, "tickets", $"{subtaskId}.json")));
        Assert.True(File.Exists(Path.Combine(host.StorageRoot, "context", $"{contextId}.json")));
        Assert.True(File.Exists(Path.Combine(host.StorageRoot, "comments", $"{commentId}.json")));
        Assert.True(File.Exists(Path.Combine(host.StorageRoot, "resources", $"{resourceId}.json")));
        Assert.True(File.Exists(Path.Combine(host.StorageRoot, "status-messages", $"{statusId}.json")));
        Assert.NotEmpty(Directory.EnumerateFiles(Path.Combine(host.StorageRoot, "activity"), "*.json"));

        var secondaryId = (await host.InvokeAsync<ProjectCapability>(new { action = "create", name = "Secondary Project" })).Ok().Obj("project")!.Text("id")!;
        Assert.True(File.Exists(Path.Combine(host.StorageRoot, "projects", $"{secondaryId}.json")));
        Assert.Equal(projectId, (await host.InvokeAsync<ProjectCapability>(new { action = "get" })).Ok().Obj("project")!.Text("id"));

        foreach (var file in Directory.EnumerateFiles(host.StorageRoot, "*.json", SearchOption.AllDirectories))
        {
            using var parsed = JsonDocument.Parse(await File.ReadAllTextAsync(file));
            Assert.Equal(JsonValueKind.Object, parsed.RootElement.ValueKind);
        }

        var recreated = ProjectManagementSystem.ForProjectRoot(host.ProjectRoot);
        var recreatedTicketCapability = new TicketCapability(_ => recreated);
        var overviewJson = JsonSerializer.Serialize(new { action = "overview", ticketId });
        var afterRecreation = (await host.InvokeWithHostAsync(recreatedTicketCapability, overviewJson)).Ok();

        Assert.Equal(ticketId, afterRecreation.Obj("ticket")!.Text("id"));
        Assert.Equal("Lifecycle Ticket", afterRecreation.Obj("ticket")!.Text("title"));
        Assert.Equal("high", afterRecreation.Obj("ticket")!.Text("priority"));
        Assert.Equal("Initial finding", afterRecreation.Items("context")!.Single()!["title"]!.GetValue<string>());
        Assert.Equal("Research revealed a key constraint.", afterRecreation.Items("context")!.Single()!["content"]!.GetValue<string>());
        Assert.Equal(subtaskId, afterRecreation.Items("subtasks")!.Single()!["id"]!.GetValue<string>());
        Assert.Equal("Started work and recorded initial finding.", afterRecreation.Items("comments")!.Single()!["content"]!.GetValue<string>());
        Assert.Equal("Research brief", afterRecreation.Items("resources")!.Single()!["name"]!.GetValue<string>());
        Assert.Equal("Research complete; implementation starting.", afterRecreation.Items("statusMessages")!.Single()!["message"]!.GetValue<string>());
        Assert.True(afterRecreation.Items("activity")!.Count >= 6);

        var recreatedProjectCapability = new ProjectCapability(_ => recreated);
        var projects = (await host.InvokeWithHostAsync(recreatedProjectCapability, "{\"action\":\"list\"}")).Ok();
        Assert.Equal(2, projects.Number("totalCount"));

        var summary = (await host.InvokeWithHostAsync(recreatedProjectCapability, JsonSerializer.Serialize(new { action = "summary", projectId }))).Ok().Obj("summary")!;
        Assert.Equal(2, summary.Number("epicCount"));
        Assert.Equal(2, summary.Number("ticketCount"));
        Assert.Equal(1, summary.Number("contextCount"));
        Assert.Equal(1, summary.Number("commentCount"));
        Assert.Equal(1, summary.Number("resourceCount"));
        Assert.Equal(1, summary.Number("statusMessageCount"));
    }

    [Fact]
    public async Task NonSoftwareEventPlanningWorkflow_WorksThroughCapabilities()
    {
        using var host = new PluginTestHost();

        var project = (await host.InvokeAsync<ProjectCapability>(new
        {
            action = "create",
            name = "Community Workshop Series",
            description = "Plan and deliver three neighbourhood workshops.",
            tags = new[] { "events", "community" }
        })).Ok().Obj("project")!;
        var projectId = project.Text("id")!;

        var programme = (await host.InvokeAsync<EpicCapability>(new
        {
            action = "create",
            title = "Spring programme",
            status = "inProgress",
            priority = "high",
            tags = new[] { "spring" }
        })).Ok().Obj("epic")!;
        var programmeId = programme.Text("id")!;

        var venue = (await host.InvokeAsync<TicketCapability>(new
        {
            action = "create",
            title = "Book community hall",
            type = "Procurement",
            status = "inProgress",
            priority = "high",
            assignee = "Coordinator",
            epicId = programmeId,
            metadata = new Dictionary<string, object> { ["capacity"] = 80 }
        })).Ok().Obj("ticket")!;
        var venueId = venue.Text("id")!;

        var rampSubtask = (await host.InvokeAsync<TicketCapability>(new
        {
            action = "create-subtask",
            parentTicketId = venueId,
            title = "Confirm accessibility ramp",
            type = "Verification",
            status = "completed"
        })).Ok().Obj("ticket")!;
        var rampSubtaskId = rampSubtask.Text("id")!;

        var materials = (await host.InvokeAsync<TicketCapability>(new
        {
            action = "create",
            title = "Design session materials",
            type = "Design",
            epicId = programmeId
        })).Ok().Obj("ticket")!;
        var materialsId = materials.Text("id")!;

        var delivery = (await host.InvokeAsync<TicketCapability>(new
        {
            action = "create",
            title = "Run first workshop",
            type = "Delivery",
            epicId = programmeId
        })).Ok().Obj("ticket")!;
        var deliveryId = delivery.Text("id")!;

        (await host.InvokeAsync<TicketCapability>(new { action = "add-dependency", ticketId = deliveryId, dependencyTicketId = venueId })).Ok();
        (await host.InvokeAsync<TicketCapability>(new { action = "add-dependency", ticketId = deliveryId, dependencyTicketId = materialsId })).Ok();

        var measurement = (await host.InvokeAsync<ContextCapability>(new
        {
            action = "add",
            ticketId = venueId,
            type = "Measurement",
            title = "Hall capacity measurement",
            content = "60 seated or 80 standing; ramp width 95 cm.",
            source = "Site visit 2026-05-20",
            importance = "high",
            createdBy = "coordinator",
            tags = new[] { "capacity", "accessibility" }
        })).Ok().Obj("context")!;
        Assert.Equal("Measurement", measurement.Text("type"));

        var floorPlan = (await host.InvokeAsync<ResourceCapability>(new
        {
            action = "associate",
            ticketId = venueId,
            resourceType = "design-file",
            name = "Hall floor plan",
            uri = "docs/hall-floor-plan.pdf",
            description = "Layout with seating zones and ramp"
        })).Ok().Obj("resource")!;
        var floorPlanId = floorPlan.Text("id")!;

        var decision = (await host.InvokeAsync<ContextCapability>(new
        {
            action = "add",
            ticketId = venueId,
            type = "Decision",
            title = "Layout choice",
            content = "Use theatre seating for 60 with accessible side aisle.",
            importance = "high",
            relatedResourceIds = new[] { floorPlanId },
            createdBy = "coordinator"
        })).Ok().Obj("context")!;
        Assert.NotNull(decision.Text("id"));

        var statusMessage = (await host.InvokeAsync<StatusMessageCapability>(new
        {
            action = "create",
            ticketId = venueId,
            author = "Coordinator",
            message = "Awaiting signed venue contract.",
            status = "awaiting_approval"
        })).Ok().Obj("statusMessage")!;
        Assert.Equal("awaiting_approval", statusMessage.Text("status"));

        (await host.InvokeAsync<CommentCapability>(new
        {
            action = "add",
            targetId = venueId,
            targetType = "ticket",
            author = "Coordinator",
            content = "Ramp checked during site visit; measurements recorded."
        })).Ok();

        var venueOverview = (await host.InvokeAsync<TicketCapability>(new { action = "overview", ticketId = venueId })).Ok();
        Assert.Equal(2, venueOverview.Items("context")!.Count);
        Assert.Single(venueOverview.Items("resources")!);
        Assert.Single(venueOverview.Items("statusMessages")!);
        Assert.Single(venueOverview.Items("comments")!);
        Assert.Equal(rampSubtaskId, venueOverview.Items("subtasks")!.Single()!["id"]!.GetValue<string>());

        var deliveryTicket = (await host.InvokeAsync<TicketCapability>(new { action = "get", ticketId = deliveryId })).Ok().Obj("ticket")!;
        Assert.Equal(2, deliveryTicket.Items("dependencies")!.Count);

        (await host.InvokeAsync<TicketCapability>(new { action = "change-status", ticketId = venueId, status = "completed" })).Ok();
        (await host.InvokeAsync<TicketCapability>(new { action = "change-status", ticketId = materialsId, status = "completed" })).Ok();
        (await host.InvokeAsync<TicketCapability>(new { action = "change-status", ticketId = deliveryId, status = "completed" })).Ok();
        (await host.InvokeAsync<EpicCapability>(new { action = "update", epicId = programmeId, status = "completed" })).Ok();

        var summary = (await host.InvokeAsync<ProjectCapability>(new { action = "summary", projectId })).Ok().Obj("summary")!;
        Assert.Equal(1, summary.Number("epicCount"));
        Assert.Equal(4, summary.Number("ticketCount"));
        Assert.Equal(4, summary.Number("completedTicketCount"));
        Assert.Equal(100, summary.Number("progressPercent"));
        Assert.Equal(2, summary.Number("contextCount"));
        Assert.Equal(1, summary.Number("resourceCount"));
        Assert.Equal(1, summary.Number("statusMessageCount"));
        Assert.Equal(1, summary.Number("commentCount"));

        var progress = (await host.InvokeAsync<EpicCapability>(new { action = "progress", epicId = programmeId })).Ok().Obj("progress")!;
        Assert.Equal(4, progress.Number("ticketCount"));
        Assert.Equal(100, progress.Number("progressPercent"));

        var search = (await host.InvokeAsync<SearchCapability>(new { action = "search", query = "workshop", pageSize = 20 })).Ok();
        Assert.True(search.Number("totalCount") >= 2);
        var contextSearch = (await host.InvokeAsync<SearchCapability>(new { action = "context", query = "accessibility" })).Ok();
        Assert.Equal("Hall capacity measurement", contextSearch.Items("results")!.Single()!["title"]!.GetValue<string>());
        var resourceSearch = (await host.InvokeAsync<SearchCapability>(new { action = "resources", query = "floor plan" })).Ok();
        Assert.Equal("Hall floor plan", resourceSearch.Items("results")!.Single()!["title"]!.GetValue<string>());

        var activity = (await host.InvokeAsync<ActivityCapability>(new { action = "list", projectId, pageSize = 100 })).Ok();
        Assert.True(activity.Number("totalCount") > 15);
    }

    [Fact]
    public async Task ConcurrentCapabilityInvocations_PreserveDataIntegrity()
    {
        using var host = new PluginTestHost();
        var projectId = (await host.InvokeAsync<ProjectCapability>(new { action = "create", name = "Concurrency Project" })).Ok().Obj("project")!.Text("id")!;
        var ticketId = (await host.InvokeAsync<TicketCapability>(new { action = "create", title = "Shared ticket" })).Ok().Obj("ticket")!.Text("id")!;

        var contextTasks = Enumerable.Range(0, 20).Select(index => host.InvokeAsync<ContextCapability>(new
        {
            action = "add",
            ticketId,
            title = $"Concurrent finding {index}",
            content = $"Content body {index}",
            createdBy = "worker",
            tags = new[] { "concurrent" }
        })).ToArray();
        var ticketTasks = Enumerable.Range(0, 10).Select(index => host.InvokeAsync<TicketCapability>(new
        {
            action = "create",
            title = $"Concurrent ticket {index}",
            tags = new[] { "concurrent" }
        })).ToArray();
        var allResults = await Task.WhenAll(contextTasks.Concat(ticketTasks));
        Assert.All(allResults, result => Assert.True(result.Success, result.Error));

        var updateTasks = Enumerable.Range(0, 12).Select(index => host.InvokeAsync<TicketCapability>(new
        {
            action = "update",
            ticketId,
            title = $"Concurrent title {index}"
        })).ToArray();
        var updateResults = await Task.WhenAll(updateTasks);
        Assert.All(updateResults, result => Assert.True(result.Success, result.Error));

        var contexts = (await host.InvokeAsync<ContextCapability>(new { action = "list", ticketId })).Ok();
        Assert.Equal(20, contexts.Number("count"));
        Assert.Equal(20, contexts.Items("context")!.Select(node => node!["id"]!.GetValue<string>()).Distinct().Count());

        var ticketList = (await host.InvokeAsync<TicketCapability>(new { action = "list", projectId, pageSize = 100 })).Ok();
        Assert.Equal(11, ticketList.Number("totalCount"));

        var finalTicket = (await host.InvokeAsync<TicketCapability>(new { action = "get", ticketId })).Ok().Obj("ticket")!;
        Assert.StartsWith("Concurrent title ", finalTicket.Text("title"));

        var summary = (await host.InvokeAsync<ProjectCapability>(new { action = "summary", projectId })).Ok().Obj("summary")!;
        Assert.Equal(11, summary.Number("ticketCount"));
        Assert.Equal(20, summary.Number("contextCount"));
        Assert.True(summary.Number("activityCount") >= 20 + 10 + 12);

        var jsonFiles = Directory.EnumerateFiles(host.StorageRoot, "*.json", SearchOption.AllDirectories).ToList();
        Assert.True(jsonFiles.Count >= 40);
        foreach (var file in jsonFiles)
        {
            using var document = JsonDocument.Parse(await File.ReadAllTextAsync(file));
            Assert.Equal(JsonValueKind.Object, document.RootElement.ValueKind);
        }

        Assert.Empty(Directory.EnumerateFiles(host.StorageRoot, "*.tmp", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task DefaultCapabilityConstruction_UsesWorkspaceStorageRootViaHostCache()
    {
        var root = Path.Combine(Path.GetTempPath(), "aio-pm-default-host-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var context = new TestPluginContext(root);
            ICapability capability = new ProjectCapability();

            var createResult = await ExecuteAsync(capability, context, "{\"action\":\"create\",\"name\":\"Default Host Project\"}");
            var created = createResult.Ok();
            var projectId = created.Obj("project")!.Text("id")!;
            Assert.True(File.Exists(Path.Combine(root, ".aio", "project-tracking", "project.json")));
            Assert.Contains(projectId, await File.ReadAllTextAsync(Path.Combine(root, ".aio", "project-tracking", "project.json")));

            var getResult = await ExecuteAsync(new ProjectCapability(), context, "{\"action\":\"get\"}");
            Assert.Equal(projectId, getResult.Ok().Obj("project")!.Text("id"));

            var ticketResult = await ExecuteAsync(new TicketCapability(), context, "{\"action\":\"create\",\"title\":\"Host ticket\"}");
            var ticketId = ticketResult.Ok().Obj("ticket")!.Text("id")!;
            Assert.True(File.Exists(Path.Combine(root, ".aio", "project-tracking", "tickets", $"{ticketId}.json")));

            var overview = await ExecuteAsync(new TicketCapability(), context, $"{{\"action\":\"overview\",\"ticketId\":\"{ticketId}\"}}");
            Assert.Equal("Host ticket", overview.Ok().Obj("ticket")!.Text("title"));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }

        static async Task<CapabilityResult> ExecuteAsync(ICapability capability, TestPluginContext context, string json)
        {
            using var document = JsonDocument.Parse(json);
            var invocation = new CapabilityInvocation
            {
                ExecutionId = "exec_test",
                CapabilityId = capability.Describe().Id,
                Arguments = document.RootElement.Clone(),
                Services = context,
                Execution = null!
            };
            return await capability.ExecuteAsync(invocation, CancellationToken.None);
        }
    }
}
