using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;
using ProjectManagement.Sdk.Services;

namespace ProjectManagement.Sdk.Tests;

public class EpicServiceTests
{
    [Fact]
    public async Task CreateEpic_WithDefaults_RecordsActivity()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var epic = await host.CreateEpicAsync(project.Id, "Launch campaign");

        Assert.StartsWith("epc_", epic.Id);
        Assert.Equal(project.Id, epic.ProjectId);
        Assert.Equal("Launch campaign", epic.Title);
        Assert.Equal(TicketStatus.Backlog, epic.Status);
        Assert.Equal(Priority.Normal, epic.Priority);
        Assert.Null(epic.StartDate);
        Assert.Null(epic.DueDate);
        Assert.Equal(host.Time.GetUtcNow(), epic.CreatedAt);
        Assert.Equal(epic.CreatedAt, epic.UpdatedAt);
        Assert.Empty(epic.Tags);
        Assert.Empty(epic.Metadata);

        var activity = Assert.Single(await host.Activity.GetByProjectAsync(project.Id), entry => entry.ActivityType == ActivityTypes.EpicCreated);
        Assert.Equal(epic.Id, activity.TargetId);
        Assert.Equal(ProjectItemType.Epic, activity.TargetType);
    }

    [Fact]
    public async Task CreateEpic_ValidatesProjectTitleAndDates()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();

        var missingProject = await Assert.ThrowsAsync<EntityNotFoundException>(() =>
            host.CreateEpicAsync("epc_unknown", "Title"));
        Assert.Equal("not_found", missingProject.ErrorCode);

        var emptyTitle = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Epics.CreateAsync(new CreateEpicRequest { ProjectId = project.Id, Title = " " }));
        Assert.Equal("validation_failed", emptyTitle.ErrorCode);

        var start = new DateTimeOffset(2026, 3, 10, 0, 0, 0, TimeSpan.Zero);
        var badDates = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Epics.CreateAsync(new CreateEpicRequest
            {
                ProjectId = project.Id,
                Title = "Bad dates",
                StartDate = start,
                DueDate = start.AddDays(-1)
            }));
        Assert.Equal("validation_failed", badDates.ErrorCode);
    }

    [Fact]
    public async Task UpdateEpic_ChangesFieldsDatesAndRecordsActivity()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var start = new DateTimeOffset(2026, 2, 1, 0, 0, 0, TimeSpan.Zero);
        var due = start.AddDays(14);
        var epic = await host.Epics.CreateAsync(new CreateEpicRequest
        {
            ProjectId = project.Id,
            Title = "Initial",
            Description = "Initial description",
            StartDate = start,
            DueDate = due,
            Tags = ["phase-1"]
        });
        host.Time.Advance(TimeSpan.FromHours(3));

        var updated = await host.Epics.UpdateAsync(new UpdateEpicRequest
        {
            EpicId = epic.Id,
            Title = "Revised",
            Description = "",
            Status = TicketStatus.InProgress,
            Priority = Priority.High,
            DueDate = due.AddDays(7),
            Tags = ["phase-1", "urgent"],
            Author = "lead"
        });

        Assert.Equal("Revised", updated.Title);
        Assert.Equal(string.Empty, updated.Description);
        Assert.Equal(TicketStatus.InProgress, updated.Status);
        Assert.Equal(Priority.High, updated.Priority);
        Assert.Equal(start, updated.StartDate);
        Assert.Equal(due.AddDays(7), updated.DueDate);
        Assert.Equal(["phase-1", "urgent"], updated.Tags);
        Assert.Equal(host.Time.GetUtcNow(), updated.UpdatedAt);
        Assert.Equal(epic.CreatedAt, updated.CreatedAt);

        var cleared = await host.Epics.UpdateAsync(new UpdateEpicRequest
        {
            EpicId = epic.Id,
            ClearStartDate = true,
            ClearDueDate = true
        });
        Assert.Null(cleared.StartDate);
        Assert.Null(cleared.DueDate);

        var conflict = await Assert.ThrowsAsync<ValidationException>(() => host.Epics.UpdateAsync(new UpdateEpicRequest
        {
            EpicId = epic.Id,
            ClearDueDate = true,
            DueDate = due
        }));
        Assert.Equal("validation_failed", conflict.ErrorCode);

        var updatedActivity = await host.Activity.GetByProjectAsync(project.Id);
        Assert.True(updatedActivity.Count(entry => entry.ActivityType == ActivityTypes.EpicUpdated) >= 2);
    }

    [Fact]
    public async Task UpdateEpic_ValidatesDateRangeAgainstExistingDates()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var epic = await host.Epics.CreateAsync(new CreateEpicRequest
        {
            ProjectId = project.Id,
            Title = "Scheduled",
            StartDate = new DateTimeOffset(2026, 5, 10, 0, 0, 0, TimeSpan.Zero)
        });

        await Assert.ThrowsAsync<ValidationException>(() => host.Epics.UpdateAsync(new UpdateEpicRequest
        {
            EpicId = epic.Id,
            DueDate = new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero)
        }));
    }

    [Fact]
    public async Task DeleteEpic_UnlinksTickets_DeletesEpicComments_AndKeepsActivity()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var epic = await host.CreateEpicAsync(project.Id, "Temporary epic");
        var ticket1 = await host.CreateTicketAsync(project.Id, "Ticket 1", epicId: epic.Id);
        var ticket2 = await host.CreateTicketAsync(project.Id, "Ticket 2", epicId: epic.Id);
        var epicComment = await host.AddCommentAsync(epic.Id, ProjectItemType.Epic, "Epic comment");
        var ticketComment = await host.AddCommentAsync(ticket1.Id, ProjectItemType.Ticket, "Ticket comment");

        await host.Epics.DeleteAsync(epic.Id);

        Assert.Null(await host.Epics.GetAsync(epic.Id));
        var unlinked1 = await host.Tickets.GetAsync(ticket1.Id);
        var unlinked2 = await host.Tickets.GetAsync(ticket2.Id);
        Assert.NotNull(unlinked1);
        Assert.NotNull(unlinked2);
        Assert.Null(unlinked1!.EpicId);
        Assert.Null(unlinked2!.EpicId);
        Assert.NotEqual(ticket1, unlinked1);
        Assert.NotEmpty(await host.Comments.GetByTargetAsync(ticket1.Id, ProjectItemType.Ticket));
        Assert.DoesNotContain(host.Storage.Raw.Keys, key => key.Contains(epicComment.Id, StringComparison.Ordinal));
        Assert.Contains(host.Storage.Raw.Keys, key => key.Contains(ticketComment.Id, StringComparison.Ordinal));

        var activity = await host.Activity.GetByProjectAsync(project.Id);
        Assert.Contains(activity, entry => entry.ActivityType == ActivityTypes.EpicDeleted && entry.TargetId == epic.Id);
        Assert.Contains(activity, entry => entry.ActivityType == ActivityTypes.TicketUpdated && entry.TargetId == ticket1.Id);
    }

    [Fact]
    public async Task GetProgress_CalculatesFromTicketsAndExcludesCancelledFromDenominator()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var epic = await host.CreateEpicAsync(project.Id, "Delivery");
        await host.CreateTicketAsync(project.Id, "Done 1", epicId: epic.Id, status: TicketStatus.Completed);
        await host.CreateTicketAsync(project.Id, "Done 2", epicId: epic.Id, status: TicketStatus.Completed);
        await host.CreateTicketAsync(project.Id, "Active", epicId: epic.Id, status: TicketStatus.InProgress);
        await host.CreateTicketAsync(project.Id, "Stuck", epicId: epic.Id, status: TicketStatus.Blocked);
        await host.CreateTicketAsync(project.Id, "Dropped", epicId: epic.Id, status: TicketStatus.Cancelled);
        await host.CreateTicketAsync(project.Id, "Waiting", epicId: epic.Id, status: TicketStatus.Backlog);
        await host.CreateTicketAsync(project.Id, "Other epic ticket", epicId: null, status: TicketStatus.Completed);

        var progress = await host.Epics.GetProgressAsync(epic.Id);

        Assert.Equal(epic.Id, progress.EpicId);
        Assert.Equal("Delivery", progress.EpicTitle);
        Assert.Equal(TicketStatus.Backlog, progress.Status);
        Assert.Equal(6, progress.TicketCount);
        Assert.Equal(2, progress.CompletedTicketCount);
        Assert.Equal(1, progress.InProgressTicketCount);
        Assert.Equal(1, progress.BlockedTicketCount);
        Assert.Equal(1, progress.CancelledTicketCount);
        Assert.Equal(40, progress.ProgressPercent);
        Assert.Equal(host.Time.GetUtcNow(), progress.CalculatedAt);

        var emptyEpic = await host.CreateEpicAsync(project.Id, "Empty");
        Assert.Equal(0, (await host.Epics.GetProgressAsync(emptyEpic.Id)).ProgressPercent);

        var missing = await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Epics.GetProgressAsync("epc_unknown"));
        Assert.Equal("not_found", missing.ErrorCode);
    }

    [Fact]
    public async Task GetProgress_UsesConfigurableCalculator()
    {
        var host = new SdkTestHost(progressCalculator: new FixedProgressCalculator(77.5));
        var project = await host.CreateProjectAsync();
        var epic = await host.CreateEpicAsync(project.Id);

        var progress = await host.Epics.GetProgressAsync(epic.Id);

        Assert.Equal(77.5, progress.ProgressPercent);
        Assert.Equal("custom-calculator", progress.EpicTitle);
        Assert.Equal(epic.Id, progress.EpicId);
    }

    [Fact]
    public async Task QueryEpics_FiltersByStatusPriorityTagsAndTextWithPagination()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        await host.Epics.CreateAsync(new CreateEpicRequest { ProjectId = project.Id, Title = "Field sampling", Status = TicketStatus.InProgress, Priority = Priority.High, Tags = ["field", "q1"] });
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.Epics.CreateAsync(new CreateEpicRequest { ProjectId = project.Id, Title = "Lab analysis", Status = TicketStatus.Backlog, Priority = Priority.Normal, Tags = ["lab", "q1"] });
        host.Time.Advance(TimeSpan.FromMinutes(1));
        await host.Epics.CreateAsync(new CreateEpicRequest { ProjectId = project.Id, Title = "Report writing", Status = TicketStatus.InProgress, Priority = Priority.High, Tags = ["writing"] });

        var all = await host.Epics.QueryAsync(new EpicQuery { ProjectId = project.Id, Page = 1, PageSize = 2 });
        Assert.Equal(3, all.TotalCount);
        Assert.Equal(2, all.Items.Count);
        Assert.Equal(2, all.TotalPages);
        Assert.True(all.HasNextPage);
        Assert.False(all.HasPreviousPage);

        var secondPage = await host.Epics.QueryAsync(new EpicQuery { ProjectId = project.Id, Page = 2, PageSize = 2 });
        Assert.Equal("Report writing", Assert.Single(secondPage.Items).Title);
        Assert.True(secondPage.HasPreviousPage);
        Assert.False(secondPage.HasNextPage);

        var activeHigh = await host.Epics.QueryAsync(new EpicQuery { ProjectId = project.Id, Status = TicketStatus.InProgress, Priority = Priority.High, PageSize = 10 });
        Assert.Equal(2, activeHigh.TotalCount);

        var q1 = await host.Epics.QueryAsync(new EpicQuery { ProjectId = project.Id, Tags = ["q1"], PageSize = 10 });
        Assert.Equal(2, q1.TotalCount);

        var text = await host.Epics.QueryAsync(new EpicQuery { ProjectId = project.Id, Text = "sampling", PageSize = 10 });
        Assert.Equal("Field sampling", Assert.Single(text.Items).Title);
    }

    [Fact]
    public async Task GetEpicsByProject_ThrowsForMissingProjectAndReturnsOrdered()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var first = await host.CreateEpicAsync(project.Id, "First");
        host.Time.Advance(TimeSpan.FromMinutes(1));
        var second = await host.CreateEpicAsync(project.Id, "Second");

        var epics = await host.Epics.GetByProjectAsync(project.Id);
        Assert.Equal([first.Id, second.Id], epics.Select(e => e.Id));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Epics.GetByProjectAsync("prj_missing"));
        await Assert.ThrowsAsync<ValidationException>(() => host.Epics.GetByProjectAsync("bad/id"));
    }

    private sealed class FixedProgressCalculator(double percentage) : IEpicProgressCalculator
    {
        public EpicProgress Calculate(Epic epic, IReadOnlyList<Ticket> tickets, DateTimeOffset calculatedAt) => new()
        {
            EpicId = epic.Id,
            EpicTitle = "custom-calculator",
            Status = epic.Status,
            TicketCount = tickets.Count,
            ProgressPercent = percentage,
            CalculatedAt = calculatedAt
        };
    }
}
