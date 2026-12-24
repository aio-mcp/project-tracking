using ProjectManagement.Plugin.Capabilities;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Plugin.Tests;

public class ActivitySearchCapabilityTests
{
    private static async Task<(string ProjectId, string TicketId, string BetaProjectId, string BetaTicketId)> SeedAsync(PluginTestHost host)
    {
        var alpha = await host.System.Projects.CreateProjectAsync(new CreateProjectRequest { Name = "Alpha Project", Description = "Alpha initiative", Tags = ["core"] });
        host.Time.Advance(TimeSpan.FromMinutes(1));
        var beta = await host.System.Projects.CreateProjectAsync(new CreateProjectRequest { Name = "Beta Project", Description = "Beta initiative" });
        host.Time.Advance(TimeSpan.FromMinutes(1));
        var epic = await host.System.Epics.CreateAsync(new CreateEpicRequest { ProjectId = alpha.Id, Title = "Alpha Epic", Description = "Epic for alpha", Priority = Priority.High, Tags = ["core"] });
        var ticket = await host.System.Tickets.CreateAsync(new CreateTicketRequest
        {
            ProjectId = alpha.Id,
            EpicId = epic.Id,
            Title = "Alpha Ticket",
            Description = "Investigate alpha behavior",
            Priority = Priority.High,
            Status = TicketStatus.InProgress,
            Tags = ["alpha", "core"]
        });
        await host.System.Context.AddAsync(new AddTicketContextRequest
        {
            TicketId = ticket.Id,
            Type = TicketContextTypes.Research,
            Title = "Alpha finding",
            Content = "Observed alpha pattern in readings",
            CreatedBy = "analyst",
            Tags = ["alpha"]
        });
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.System.Comments.CreateAsync(new CreateCommentRequest
        {
            TargetId = ticket.Id,
            TargetType = ProjectItemType.Ticket,
            Author = "officer",
            Content = "Reviewed by officer"
        });
        await host.System.Resources.AssociateAsync(new AssociateResourceRequest
        {
            TicketId = ticket.Id,
            ResourceType = "image",
            Name = "Alpha photo",
            Uri = "photos/alpha.jpg",
            Description = "Alpha site photo"
        });
        var betaTicket = await host.System.Tickets.CreateAsync(new CreateTicketRequest
        {
            ProjectId = beta.Id,
            Title = "Beta Ticket",
            Description = "Beta work item",
            Tags = ["beta"]
        });
        return (alpha.Id, ticket.Id, beta.Id, betaTicket.Id);
    }

    [Fact]
    public async Task ActivityCapability_ListsFiltersPaginatesAndGetsEntries()
    {
        using var host = new PluginTestHost();
        var ids = await SeedAsync(host);

        var list = (await host.InvokeAsync<ActivityCapability>(new { action = "list", pageSize = 100 })).Ok();
        Assert.True(list.Number("totalCount") >= 6);
        Assert.True(list.Items("activity")!.Count >= 6);
        var firstEntry = list.Items("activity")![0]!.AsObject();
        var activityId = firstEntry["id"]!.GetValue<string>();
        Assert.StartsWith("act_", activityId);
        Assert.Equal(ids.ProjectId, firstEntry["projectId"]!.GetValue<string>());

        var got = (await host.InvokeAsync<ActivityCapability>(new { action = "get", activityId })).Ok().Obj("activity")!;
        Assert.Equal(activityId, got.Text("id"));

        var byTarget = (await host.InvokeAsync<ActivityCapability>(new
        {
            action = "list",
            targetId = ids.TicketId,
            targetType = "ticket",
            activityTypes = new[] { "context.added" }
        })).Ok();
        Assert.Equal(1, byTarget.Number("totalCount"));
        var contextActivity = byTarget.Items("activity")!.Single()!.AsObject();
        Assert.Equal("context.added", contextActivity["activityType"]!.GetValue<string>());
        Assert.Equal(ids.TicketId, contextActivity["targetId"]!.GetValue<string>());

        var byAuthor = (await host.InvokeAsync<ActivityCapability>(new { action = "list", author = "analyst" })).Ok();
        Assert.All(byAuthor.Items("activity")!, entry => Assert.Equal("analyst", entry!["author"]!.GetValue<string>()));

        var betaActivities = (await host.InvokeAsync<ActivityCapability>(new { action = "list", projectId = ids.BetaProjectId })).Ok();
        Assert.All(betaActivities.Items("activity")!, entry => Assert.Equal(ids.BetaProjectId, entry!["projectId"]!.GetValue<string>()));

        var betaTarget = (await host.InvokeAsync<ActivityCapability>(new { action = "list", targetId = ids.BetaTicketId })).Ok();
        Assert.Equal("ticket.created", betaTarget.Items("activity")!.Single()!["activityType"]!.GetValue<string>());

        var byDate = (await host.InvokeAsync<ActivityCapability>(new
        {
            action = "list",
            projectId = ids.ProjectId,
            from = "2026-06-01T08:00:00Z",
            to = "2026-06-01T08:01:30Z"
        })).Ok();
        Assert.All(byDate.Items("activity")!, entry => Assert.Equal(ids.ProjectId, entry!["projectId"]!.GetValue<string>()));
        Assert.True(byDate.Number("totalCount") > 0);
        var future = (await host.InvokeAsync<ActivityCapability>(new
        {
            action = "list",
            projectId = ids.ProjectId,
            from = "2030-01-01T00:00:00Z"
        })).Ok();
        Assert.Equal(0, future.Number("totalCount"));

        var page1 = (await host.InvokeAsync<ActivityCapability>(new { action = "list", projectId = ids.ProjectId, page = 1, pageSize = 2 })).Ok();
        Assert.Equal(2, page1.Items("activity")!.Count);
        Assert.Equal(1, page1.Number("page"));
        Assert.Equal(2, page1.Number("pageSize"));
        Assert.True(page1.Flag("hasNextPage"));
        var lastPage = (await host.InvokeAsync<ActivityCapability>(new { action = "list", projectId = ids.ProjectId, page = page1.Number("totalPages")!.Value, pageSize = 2 })).Ok();
        Assert.False(lastPage.Flag("hasNextPage"));
        Assert.Equal(2, lastPage.Items("activity")!.Count);

        (await host.InvokeAsync<ActivityCapability>(new { action = "get" })).Failed("invalid_arguments");
        (await host.InvokeAsync<ActivityCapability>(new { action = "get", activityId = "act_missing" })).Failed("not_found");
        (await host.InvokeAsync<ActivityCapability>(new { action = "list", projectId = "prj_missing" })).Failed("not_found");
        (await host.InvokeAsync<ActivityCapability>(new { action = "list", projectId = ids.ProjectId, from = "2026-06-02T00:00:00Z", to = "2026-06-01T00:00:00Z" })).Failed("validation_failed");
        (await host.InvokeAsync<ActivityCapability>(new { action = "list", page = 0 })).Failed("validation_failed");
        (await host.InvokeAsync<ActivityCapability>(new { action = "unknown" })).Failed("invalid_arguments");
    }

    [Fact]
    public async Task SearchCapability_SearchesAllEntitiesAndAppliesFilters()
    {
        using var host = new PluginTestHost();
        var ids = await SeedAsync(host);

        var unified = (await host.InvokeAsync<SearchCapability>(new { action = "search", query = "alpha", pageSize = 20 })).Ok();
        var types = unified.Items("results")!.Select(node => node!["entityType"]!.GetValue<string>()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.Contains("project", types);
        Assert.Contains("epic", types);
        Assert.Contains("ticket", types);
        Assert.Contains("context", types);
        Assert.Contains("resource", types);
        Assert.DoesNotContain("comment", types);
        Assert.All(unified.Items("results")!, item => Assert.Equal(ids.ProjectId, item!["projectId"]!.GetValue<string>()));
        Assert.All(unified.Items("results")!, item => Assert.False(string.IsNullOrWhiteSpace(item!["snippet"]?.GetValue<string>())));

        var ticketsOnly = (await host.InvokeAsync<SearchCapability>(new { action = "search", query = "alpha", entityTypes = new[] { "tickets" } })).Ok();
        Assert.Equal("ticket", ticketsOnly.Items("results")!.Single()!["entityType"]!.GetValue<string>());
        Assert.Equal(ids.TicketId, ticketsOnly.Items("results")!.Single()!["id"]!.GetValue<string>());

        var contextOnly = (await host.InvokeAsync<SearchCapability>(new { action = "context", query = "alpha" })).Ok();
        Assert.Equal("context", contextOnly.Items("results")!.Single()!["entityType"]!.GetValue<string>());

        var projectsOnly = (await host.InvokeAsync<SearchCapability>(new { action = "projects", query = "alpha" })).Ok();
        Assert.Equal(ids.ProjectId, projectsOnly.Items("results")!.Single()!["id"]!.GetValue<string>());

        var epicsOnly = (await host.InvokeAsync<SearchCapability>(new { action = "epics", query = "alpha" })).Ok();
        Assert.Equal("epic", epicsOnly.Items("results")!.Single()!["entityType"]!.GetValue<string>());

        var commentsOnly = (await host.InvokeAsync<SearchCapability>(new { action = "comments", query = "officer" })).Ok();
        Assert.Equal("comment", commentsOnly.Items("results")!.Single()!["entityType"]!.GetValue<string>());

        var resourcesOnly = (await host.InvokeAsync<SearchCapability>(new { action = "resources", query = "alpha" })).Ok();
        Assert.Equal("resource", resourcesOnly.Items("results")!.Single()!["entityType"]!.GetValue<string>());

        var scopedDefault = (await host.InvokeAsync<SearchCapability>(new { action = "search", query = "beta" })).Ok();
        Assert.Equal(0, scopedDefault.Number("totalCount"));

        var allProjects = (await host.InvokeAsync<SearchCapability>(new { action = "search", query = "beta", allProjects = true })).Ok();
        Assert.Equal(2, allProjects.Number("totalCount"));
        Assert.All(allProjects.Items("results")!, item => Assert.Equal(ids.BetaProjectId, item!["projectId"]!.GetValue<string>()));

        var betaScoped = (await host.InvokeAsync<SearchCapability>(new { action = "search", query = "beta", projectId = ids.BetaProjectId })).Ok();
        Assert.Equal(2, betaScoped.Number("totalCount"));

        var highPriority = (await host.InvokeAsync<SearchCapability>(new { action = "search", priority = "high" })).Ok();
        Assert.Equal(2, highPriority.Number("totalCount"));
        Assert.All(highPriority.Items("results")!, item => Assert.Equal("high", item!["priority"]!.GetValue<string>()));

        var byStatus = (await host.InvokeAsync<SearchCapability>(new { action = "search", status = "in-progress" })).Ok();
        Assert.Equal(ids.TicketId, byStatus.Items("results")!.Single()!["id"]!.GetValue<string>());

        var byTags = (await host.InvokeAsync<SearchCapability>(new { action = "search", tags = new[] { "alpha", "core" } })).Ok();
        Assert.Equal(ids.TicketId, byTags.Items("results")!.Single()!["id"]!.GetValue<string>());

        var paged = (await host.InvokeAsync<SearchCapability>(new { action = "search", query = "alpha", page = 1, pageSize = 2 })).Ok();
        Assert.Equal(2, paged.Items("results")!.Count);
        Assert.True(paged.Number("totalCount") >= 5);
        Assert.True(paged.Flag("hasNextPage"));
        Assert.Equal(2, paged.Number("pageSize"));

        (await host.InvokeAsync<SearchCapability>(new { action = "search", entityTypes = new[] { "banana" } })).Failed("invalid_arguments");
        (await host.InvokeAsync<SearchCapability>(new { action = "search", projectId = "prj_missing" })).Failed("not_found");
        (await host.InvokeAsync<SearchCapability>(new { action = "search", page = 0 })).Failed("validation_failed");
        (await host.InvokeAsync<SearchCapability>(new { action = "unknown" })).Failed("invalid_arguments");
        (await host.InvokeAsync<SearchCapability>("{\"action\":\"search\",\"query\":123}")).Failed("invalid_arguments");
    }
}
