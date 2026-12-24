using System.Text.Json;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Sdk.Tests;

public class NonSoftwareWorkflowTests
{
    [Fact]
    public async Task SoilStudyWorkflow_UsesTicketsSubtasksContextResourcesStatusAndSearch()
    {
        var host = new SdkTestHost();
        var project = await host.Projects.CreateProjectAsync(new CreateProjectRequest
        {
            Name = "Community Garden Soil Study",
            Description = "Measure soil conditions and recommend amendments.",
            Tags = ["research", "soil"],
            Metadata = new Dictionary<string, JsonElement> { ["season"] = JsonSerializer.SerializeToElement("spring") }
        });
        var samplingEpic = await host.Epics.CreateAsync(new CreateEpicRequest
        {
            ProjectId = project.Id,
            Title = "Field sampling",
            Description = "Collect and label samples from all plots.",
            Status = TicketStatus.InProgress,
            Priority = Priority.High,
            StartDate = new DateTimeOffset(2026, 3, 1, 0, 0, 0, TimeSpan.Zero),
            DueDate = new DateTimeOffset(2026, 3, 15, 0, 0, 0, TimeSpan.Zero),
            Tags = ["fieldwork"]
        });
        var labEpic = await host.CreateEpicAsync(project.Id, "Lab analysis", TicketStatus.Backlog, Priority.Normal);

        var collect = await host.Tickets.CreateAsync(new CreateTicketRequest
        {
            ProjectId = project.Id,
            EpicId = samplingEpic.Id,
            Title = "Collect samples from Plot A",
            Description = "Collect topsoil samples from the five marked points.",
            Type = "SampleCollection",
            Priority = Priority.High,
            Status = TicketStatus.InProgress,
            Assignee = "Field lead",
            Tags = ["plot-a", "fieldwork"],
            Metadata = new Dictionary<string, JsonElement> { ["plot"] = JsonSerializer.SerializeToElement("A"), ["points"] = JsonSerializer.SerializeToElement(5) }
        });
        var kitSubtask = await host.Tickets.CreateSubtaskAsync(collect.Id, new CreateTicketRequest
        {
            Title = "Prepare sampling kit",
            Type = "Preparation",
            Status = TicketStatus.Completed
        });
        host.Time.Advance(TimeSpan.FromMinutes(1));
        var gpsSubtask = await host.Tickets.CreateSubtaskAsync(collect.Id, new CreateTicketRequest
        {
            Title = "Record plot GPS coordinates",
            Type = "Measurement",
            Status = TicketStatus.Completed
        });
        var labTicket = await host.Tickets.CreateAsync(new CreateTicketRequest
        {
            ProjectId = project.Id,
            EpicId = labEpic.Id,
            Title = "Analyse Plot A samples",
            Type = "LabAnalysis",
            Priority = Priority.Normal,
            Tags = ["lab", "plot-a"]
        });
        await host.Tickets.AddDependencyAsync(labTicket.Id, collect.Id);

        var sensor = await host.Resources.AssociateAsync(new AssociateResourceRequest
        {
            TicketId = collect.Id,
            ResourceType = "dataset",
            Name = "Plot A sensor export",
            Uri = "data/plot-a-sensor.csv",
            Description = "Raw 15-minute readings for the sampling week",
            Metadata = new Dictionary<string, JsonElement> { ["instrument"] = JsonSerializer.SerializeToElement("S2") }
        });
        await host.Resources.AssociateAsync(new AssociateResourceRequest
        {
            TicketId = collect.Id,
            ResourceType = "image",
            Name = "Plot A sample locations",
            Uri = "photos/plot-a-locations.jpg",
            Description = "Marked sampling points"
        });

        await host.AddContextAsync(collect.Id, "Volumetric moisture at 10 cm", "14.2% volumetric moisture at 10 cm depth, sensor S2, dry conditions.", type: TicketContextTypes.Measurement, importance: ContextImportance.High, source: "sensor log S2", createdBy: "field tech", tags: ["moisture", "baseline"], relatedResourceIds: [sensor.Id], metadata: new Dictionary<string, JsonElement> { ["unit"] = JsonSerializer.SerializeToElement("%"), ["depthCm"] = JsonSerializer.SerializeToElement(10) });
        await host.AddContextAsync(collect.Id, "Sampling protocol", "Five points per plot, 15 cm depth, composite into one sample bag.", type: TicketContextTypes.Requirement, importance: ContextImportance.Critical, source: "Study protocol v2", createdBy: "principal investigator", tags: ["protocol"]);
        await host.AddContextAsync(collect.Id, "Access window", "Site access limited to weekday mornings; gate code held by site manager.", type: TicketContextTypes.Constraint, importance: ContextImportance.Normal, tags: ["logistics"]);
        const string decisionContent = "Use S2 sensor for moisture readings because it was calibrated this season.";
        var decision = await host.AddContextAsync(collect.Id, "Sensor choice", decisionContent, type: TicketContextTypes.Decision, importance: ContextImportance.High, createdBy: "field lead", tags: ["equipment"]);

        await host.Comments.CreateAsync(new CreateCommentRequest
        {
            TargetId = collect.Id,
            TargetType = ProjectItemType.Ticket,
            Author = "Field lead",
            Content = "Plot A collection started; kit prepared and GPS points recorded."
        });
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.Comments.CreateAsync(new CreateCommentRequest
        {
            TargetId = collect.Id,
            TargetType = ProjectItemType.Ticket,
            Author = "AI assistant",
            Content = "Baseline moisture and sampling protocol recorded in ticket context."
        });
        const string awaitingApproval = "Samples stored; awaiting lab scheduling approval.";
        await host.StatusMessages.CreateAsync(new CreateStatusMessageRequest
        {
            TicketId = collect.Id,
            Author = "Field lead",
            Message = awaitingApproval,
            Status = StatusMessageStatuses.AwaitingApproval
        });
        await host.StatusMessages.CreateAsync(new CreateStatusMessageRequest
        {
            ProjectId = project.Id,
            Author = "AI assistant",
            Message = "Plot A baseline collection nearly complete.",
            Status = StatusMessageStatuses.InProgress
        });

        Assert.Equal("SampleCollection", collect.Type);
        Assert.Equal("A", collect.Metadata["plot"].GetString());
        Assert.Equal(decisionContent, (await host.Context.GetAsync(decision.Id))!.Content);

        var relevant = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = collect.Id, Query = "volumetric moisture", MinImportance = ContextImportance.High });
        Assert.Equal("Volumetric moisture at 10 cm", Assert.Single(relevant).Title);
        Assert.Equal([sensor.Id], relevant[0].RelatedResourceIds);

        var subtasks = await host.Tickets.GetSubtasksAsync(collect.Id);
        Assert.Equal([kitSubtask.Id, gpsSubtask.Id], subtasks.Select(s => s.Id));
        Assert.All(subtasks, s => Assert.Equal(TicketStatus.Completed, s.Status));

        var waitingMessage = await host.StatusMessages.GetByTicketAsync(collect.Id);
        Assert.Equal(awaitingApproval, Assert.Single(waitingMessage).Message);

        host.Time.Advance(TimeSpan.FromHours(2));
        await host.Tickets.ChangeStatusAsync(collect.Id, TicketStatus.Completed);
        await host.Tickets.ChangeStatusAsync(labTicket.Id, TicketStatus.InProgress);
        host.Time.Advance(TimeSpan.FromHours(2));
        await host.AddContextAsync(labTicket.Id, "Lab result pH", "pH 6.4, within target range.", type: TicketContextTypes.Measurement, importance: ContextImportance.High, tags: ["ph"]);
        await host.Tickets.ChangeStatusAsync(labTicket.Id, TicketStatus.Completed);
        await host.AddStatusAsync("AI assistant", "Lab analysis completed for Plot A.", projectId: project.Id, status: StatusMessageStatuses.Completed);
        await host.Epics.UpdateAsync(new UpdateEpicRequest { EpicId = samplingEpic.Id, Status = TicketStatus.Completed });
        await host.Epics.UpdateAsync(new UpdateEpicRequest { EpicId = labEpic.Id, Status = TicketStatus.Completed });

        var summary = await host.Projects.GetProjectSummaryAsync(project.Id);
        Assert.Equal(2, summary.EpicCount);
        Assert.Equal(4, summary.TicketCount);
        Assert.Equal(4, summary.CompletedTicketCount);
        Assert.Equal(0, summary.CancelledTicketCount);
        Assert.Equal(100, summary.ProgressPercent);
        Assert.Equal(5, summary.ContextCount);
        Assert.Equal(2, summary.ResourceCount);
        Assert.Equal(3, summary.StatusMessageCount);
        Assert.Equal(2, summary.CommentCount);

        var labProgress = await host.Epics.GetProgressAsync(labEpic.Id);
        Assert.Equal(100, labProgress.ProgressPercent);
        var samplingProgress = await host.Epics.GetProgressAsync(samplingEpic.Id);
        Assert.Equal(100, samplingProgress.ProgressPercent);
        Assert.Equal(TicketStatus.Completed, samplingProgress.Status);

        var byType = await host.Tickets.QueryAsync(new TicketQuery { ProjectId = project.Id, Type = "labanalysis", PageSize = 10 });
        Assert.Equal(labTicket.Id, Assert.Single(byType.Items).Id);

        var soilSearch = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Query = "soil", PageSize = 20 });
        Assert.Contains(soilSearch.Items, r => r.EntityType == SearchEntityType.Project);
        Assert.Contains(soilSearch.Items, r => r.EntityType == SearchEntityType.Ticket && r.Id == collect.Id);

        var measurementSearch = await host.Search.SearchAsync(new ProjectSearchRequest { ProjectId = project.Id, Query = "moisture", EntityTypes = [SearchEntityType.Context] });
        Assert.Contains(measurementSearch.Items, r => r.Title == "Volumetric moisture at 10 cm");

        var comments = await host.Comments.GetByTargetAsync(collect.Id, ProjectItemType.Ticket);
        Assert.Equal(["Field lead", "AI assistant"], comments.Select(c => c.Author));

        var activity = await host.Activity.GetByProjectAsync(project.Id);
        Assert.Contains(activity, a => a.ActivityType == ActivityTypes.TicketCompleted && a.TargetId == collect.Id);
        Assert.Contains(activity, a => a.ActivityType == ActivityTypes.ContextAdded && a.Metadata["contextType"].GetString() == TicketContextTypes.Measurement);
        Assert.Contains(activity, a => a.ActivityType == ActivityTypes.ResourceAssociated);
        Assert.Contains(activity, a => a.ActivityType == ActivityTypes.StatusMessageCreated);

        var labDependencies = (await host.Tickets.GetAsync(labTicket.Id))!.Dependencies;
        Assert.Equal([collect.Id], labDependencies);
    }

    [Fact]
    public async Task MaintenanceInspectionWorkflow_UsesCustomTypesAndProfessionSpecificMetadata()
    {
        var host = new SdkTestHost();
        var project = await host.Projects.CreateProjectAsync(new CreateProjectRequest
        {
            Name = "Rooftop HVAC Inspection",
            Tags = ["maintenance", "facilities"]
        });
        var ticket = await host.Tickets.CreateAsync(new CreateTicketRequest
        {
            ProjectId = project.Id,
            Title = "Inspect rooftop unit 3",
            Type = "Inspection",
            Priority = Priority.High,
            Status = TicketStatus.Open,
            Assignee = "Technician B"
        });
        var record = await host.AssociateResourceAsync(ticket.Id, "Unit 3 service sheet", "inspection-record", "records/unit-3.pdf", "Signed inspection sheet");
        await host.AddContextAsync(ticket.Id, "Filter pressure reading", "Static pressure 1.8 in. w.c., within specification.", type: "DiagnosticReading", importance: ContextImportance.High, source: "manometer M-12", tags: ["pressure"], relatedResourceIds: [record.Id]);
        var decision = await host.AddContextAsync(ticket.Id, "Replacement part decision", "Order filter cartridge type F-22; vendor A lead time is two days.", type: TicketContextTypes.Decision, importance: ContextImportance.High, tags: ["parts"]);
        await host.AddCommentAsync(ticket.Id, ProjectItemType.Ticket, "Inspected unit; filter cartridge worn.");
        await host.StatusMessages.CreateAsync(new CreateStatusMessageRequest
        {
            TicketId = ticket.Id,
            Author = "Technician B",
            Message = "Awaiting parts delivery before reassembly.",
            Status = StatusMessageStatuses.Blocked
        });
        var blocked = await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Blocked);
        Assert.Equal(TicketStatus.Blocked, blocked.Status);

        var context = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Types = ["diagnostic-reading"], Tags = ["pressure"] });
        Assert.Equal("Filter pressure reading", Assert.Single(context).Title);
        var classification = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Query = "F-22" });
        Assert.Equal(TicketContextTypes.Decision, Assert.Single(classification).Type);

        var sheet = Assert.Single(await host.Resources.GetByTicketAsync(ticket.Id));
        Assert.Equal("inspection-record", sheet.ResourceType);
        Assert.Equal("records/unit-3.pdf", sheet.Uri);

        var summary = await host.Projects.GetProjectSummaryAsync(project.Id);
        Assert.Equal(1, summary.TicketCount);
        Assert.Equal(1, summary.BlockedTicketCount);
        Assert.Equal(0, summary.ProgressPercent);
        Assert.Equal(2, summary.ContextCount);
        Assert.Equal(1, summary.StatusMessageCount);
        Assert.Equal(1, summary.ResourceCount);
        Assert.Equal(1, summary.CommentCount);

        var updatedDecision = await host.Context.UpdateAsync(new UpdateTicketContextRequest
        {
            ContextId = decision.Id,
            Content = "Replaced filter cartridge F-22; vendor delivered next day.",
            Author = "Technician B"
        });
        Assert.Contains("F-22", updatedDecision.Content);

        await host.Tickets.ChangeStatusAsync(ticket.Id, TicketStatus.Completed);
        var finalSummary = await host.Projects.GetProjectSummaryAsync(project.Id);
        Assert.Equal(100, finalSummary.ProgressPercent);
        Assert.Equal(1, finalSummary.CompletedTicketCount);
        Assert.Equal(2, finalSummary.ContextCount);
    }
}
