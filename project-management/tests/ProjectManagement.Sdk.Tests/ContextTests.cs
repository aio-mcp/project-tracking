using System.Text.Json;
using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Sdk.Tests;

public class ContextTests
{
    [Fact]
    public async Task AddContext_WithDefaults_CreatesIndependentlyAddressableEntry()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id, "Investigate");
        var entry = await host.AddContextAsync(ticket.Id, "First finding", "Something important");

        Assert.StartsWith("ctx_", entry.Id);
        Assert.Equal(ticket.Id, entry.TicketId);
        Assert.Equal(TicketContextTypes.General, entry.Type);
        Assert.Equal("First finding", entry.Title);
        Assert.Equal("Something important", entry.Content);
        Assert.Null(entry.Source);
        Assert.Null(entry.CreatedBy);
        Assert.Equal(ContextImportance.Normal, entry.Importance);
        Assert.Equal(host.Time.GetUtcNow(), entry.CreatedAt);
        Assert.Equal(entry.CreatedAt, entry.UpdatedAt);
        Assert.Empty(entry.Tags);
        Assert.Empty(entry.Metadata);
        Assert.Empty(entry.RelatedResourceIds);

        var loaded = await host.Context.GetAsync(entry.Id);
        Assert.Equal(entry, loaded);
        var forTicket = await host.Context.GetByTicketAsync(ticket.Id);
        Assert.Equal(entry.Id, Assert.Single(forTicket).Id);

        var activity = await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket);
        var added = Assert.Single(activity, a => a.ActivityType == ActivityTypes.ContextAdded);
        Assert.Equal("system", added.Author);

        Assert.Null(await host.Context.GetAsync("ctx_missing"));
    }

    [Fact]
    public async Task AddContext_ValidatesRequiredFieldsAndRelatedResources()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id, "Ticket");
        var otherTicket = await host.CreateTicketAsync(project.Id, "Other ticket");
        var validResource = await host.AssociateResourceAsync(ticket.Id, "Data", "dataset");
        var foreignResource = await host.AssociateResourceAsync(otherTicket.Id, "Other data", "dataset");

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.AddContextAsync("tkt_missing"));
        await Assert.ThrowsAsync<ValidationException>(() => host.Context.AddAsync(new AddTicketContextRequest { TicketId = ticket.Id, Title = " ", Content = "x" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Context.AddAsync(new AddTicketContextRequest { TicketId = ticket.Id, Title = "x", Content = " " }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Context.AddAsync(new AddTicketContextRequest
        {
            TicketId = ticket.Id,
            Title = "x",
            Content = "y",
            Importance = (ContextImportance)99
        }));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.AddContextAsync(ticket.Id, "Related", "Missing resource", relatedResourceIds: ["res_missing"]));
        await Assert.ThrowsAsync<ValidationException>(() => host.AddContextAsync(ticket.Id, "Related", "Foreign resource", relatedResourceIds: [foreignResource.Id]));
        await Assert.ThrowsAsync<ValidationException>(() => host.AddContextAsync(ticket.Id, "Related", "Bad id", relatedResourceIds: ["../escape"]));

        var linked = await host.AddContextAsync(ticket.Id, "Measurement", "14.2%", type: TicketContextTypes.Measurement, importance: ContextImportance.High, source: "https://example.test/log", createdBy: "analyst", tags: ["baseline"], relatedResourceIds: [validResource.Id], metadata: new Dictionary<string, JsonElement> { ["unit"] = JsonSerializer.SerializeToElement("%") });
        Assert.Equal(TicketContextTypes.Measurement, linked.Type);
        Assert.Equal(ContextImportance.High, linked.Importance);
        Assert.Equal("https://example.test/log", linked.Source);
        Assert.Equal("analyst", linked.CreatedBy);
        Assert.Equal([validResource.Id], linked.RelatedResourceIds);
        Assert.Equal("%", linked.Metadata["unit"].GetString());

        var activity = await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket);
        Assert.Equal("analyst", activity.First(a => a.ActivityType == ActivityTypes.ContextAdded && a.Metadata["contextId"].GetString() == linked.Id).Author);
    }

    [Fact]
    public async Task UpdateContext_ChangesOnlyTargetEntryAndMaintainsTimestamps()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id, "Ticket");
        var resource1 = await host.AssociateResourceAsync(ticket.Id, "Report", "report");
        var resource2 = await host.AssociateResourceAsync(ticket.Id, "Dataset", "dataset");
        var first = await host.AddContextAsync(ticket.Id, "First", "First content", type: TicketContextTypes.Research, importance: ContextImportance.Low, source: "https://old", createdBy: "ai", tags: ["a"], relatedResourceIds: [resource1.Id]);
        var second = await host.AddContextAsync(ticket.Id, "Second", "Second content");
        host.Time.Advance(TimeSpan.FromMinutes(10));

        var updated = await host.Context.UpdateAsync(new UpdateTicketContextRequest
        {
            ContextId = first.Id,
            Type = TicketContextTypes.Decision,
            Title = "First revised",
            Content = "Revised content",
            ClearSource = true,
            Importance = ContextImportance.Critical,
            Tags = ["b", "c"],
            Metadata = new Dictionary<string, JsonElement> { ["reviewed"] = JsonSerializer.SerializeToElement(true) },
            RelatedResourceIds = [resource2.Id],
            Author = "reviewer"
        });

        Assert.Equal(first.Id, updated.Id);
        Assert.Equal(first.CreatedAt, updated.CreatedAt);
        Assert.Equal(host.Time.GetUtcNow(), updated.UpdatedAt);
        Assert.Equal(TicketContextTypes.Decision, updated.Type);
        Assert.Equal("First revised", updated.Title);
        Assert.Equal("Revised content", updated.Content);
        Assert.Null(updated.Source);
        Assert.Equal(ContextImportance.Critical, updated.Importance);
        Assert.Equal(["b", "c"], updated.Tags);
        Assert.True(updated.Metadata["reviewed"].GetBoolean());
        Assert.Equal([resource2.Id], updated.RelatedResourceIds);
        Assert.Equal("ai", updated.CreatedBy);

        var untouched = await host.Context.GetAsync(second.Id);
        Assert.Equal(second, untouched);
        Assert.Equal(first.Id, (await host.Context.GetAsync(first.Id))!.Id);

        var activity = await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket);
        Assert.Contains(activity, a => a.ActivityType == ActivityTypes.ContextUpdated && a.Author == "reviewer");

        var noChange = await host.Context.UpdateAsync(new UpdateTicketContextRequest { ContextId = first.Id, Title = updated.Title });
        Assert.Equal(updated, noChange);

        var conflict = await Assert.ThrowsAsync<ValidationException>(() => host.Context.UpdateAsync(new UpdateTicketContextRequest
        {
            ContextId = first.Id,
            ClearSource = true,
            Source = "https://new"
        }));
        Assert.Equal("validation_failed", conflict.ErrorCode);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Context.UpdateAsync(new UpdateTicketContextRequest
        {
            ContextId = first.Id,
            RelatedResourceIds = ["res_missing"]
        }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Context.UpdateAsync(new UpdateTicketContextRequest { ContextId = "ctx_missing", Title = "x" }));
    }

    [Fact]
    public async Task DeleteContext_RemovesEntryAndRecordsActivity()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id, "Ticket");
        var entry = await host.AddContextAsync(ticket.Id, "Temporary", "To remove");

        await host.Context.DeleteAsync(entry.Id);

        Assert.Null(await host.Context.GetAsync(entry.Id));
        Assert.Empty(await host.Context.GetByTicketAsync(ticket.Id));
        var activity = await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket);
        Assert.Contains(activity, a => a.ActivityType == ActivityTypes.ContextRemoved && a.Metadata["contextId"].GetString() == entry.Id);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Context.DeleteAsync(entry.Id));
        await Assert.ThrowsAsync<ValidationException>(() => host.Context.DeleteAsync("../bad"));
    }

    [Fact]
    public async Task CustomContextTypes_AreAcceptedAndCaseSensitivePreserved()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id, "Ticket");

        var custom = await host.AddContextAsync(ticket.Id, "Vendor terms", "Net 45", type: "ProcurementNote");
        Assert.Equal("ProcurementNote", custom.Type);
        var loaded = await host.Context.GetAsync(custom.Id);
        Assert.Equal("ProcurementNote", loaded!.Type);
    }

    [Fact]
    public async Task SearchContext_FiltersByTypeTagsImportanceAndRanksRelevantEntries()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id, "Ticket");
        await host.AddContextAsync(ticket.Id, "Low note", "misc", type: TicketContextTypes.General, importance: ContextImportance.Low);
        host.Time.Advance(TimeSpan.FromSeconds(1));
        var decision = await host.AddContextAsync(ticket.Id, "High decision on flow", "Use event sourcing", type: TicketContextTypes.Decision, importance: ContextImportance.High, tags: ["architecture"]);
        host.Time.Advance(TimeSpan.FromSeconds(1));
        var measurement = await host.AddContextAsync(ticket.Id, "Measurement flow rate", "flow rate 12 L/min", type: TicketContextTypes.Measurement, importance: ContextImportance.Normal, source: "sensor log", tags: ["flow"]);
        host.Time.Advance(TimeSpan.FromSeconds(1));
        var research = await host.AddContextAsync(ticket.Id, "Research paper", "Prior study of flow", type: TicketContextTypes.Research, importance: ContextImportance.Critical, source: "https://journal.example/flow", tags: ["flow", "research"]);
        host.Time.Advance(TimeSpan.FromSeconds(1));
        var technical = await host.AddContextAsync(ticket.Id, "Technical note", "Details", type: TicketContextTypes.TechnicalNote, importance: ContextImportance.Low, tags: ["technical"]);

        var all = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id });
        Assert.Equal(5, all.Count);
        Assert.Equal(research.Id, all[0].Id);
        Assert.Equal(decision.Id, all[1].Id);
        Assert.Equal(measurement.Id, all[2].Id);
        Assert.Equal(technical.Id, all[3].Id);

        var query = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Query = "flow" });
        Assert.Equal([measurement.Id, decision.Id, research.Id], query.Select(e => e.Id));

        var types = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Types = ["decision"] });
        Assert.Equal(decision.Id, Assert.Single(types).Id);

        var normalizedType = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Types = ["technical-note"] });
        Assert.Equal(technical.Id, Assert.Single(normalizedType).Id);

        var multiType = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Types = ["decision", "measurement"] });
        Assert.Equal(2, multiType.Count);

        var tagged = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Tags = ["flow"] });
        Assert.Equal(2, tagged.Count);
        Assert.Contains(tagged, e => e.Id == measurement.Id);
        Assert.Contains(tagged, e => e.Id == research.Id);

        var exactImportance = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Importance = ContextImportance.High });
        Assert.Equal(decision.Id, Assert.Single(exactImportance).Id);

        var minImportance = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, MinImportance = ContextImportance.High });
        Assert.Equal(2, minImportance.Count);
        Assert.DoesNotContain(minImportance, e => e.Id == measurement.Id);

        var multipleTerms = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Query = "flow study" });
        Assert.Equal(research.Id, Assert.Single(multipleTerms).Id);

        var limited = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Query = "flow", Limit = 2 });
        Assert.Equal([measurement.Id, decision.Id], limited.Select(e => e.Id));

        var noMatches = await host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Query = "nonexistent-term" });
        Assert.Empty(noMatches);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = "tkt_missing" }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Context.SearchAsync(new TicketContextSearchRequest { TicketId = ticket.Id, Limit = 0 }));
        await Assert.ThrowsAsync<ValidationException>(() => host.Context.GetByTicketAsync("bad/id"));
    }

    [Fact]
    public async Task DeleteTicket_CascadesContextEntries()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var ticket = await host.CreateTicketAsync(project.Id, "Ticket");
        var entry = await host.AddContextAsync(ticket.Id, "Finding", "Details");

        await host.Tickets.DeleteAsync(ticket.Id);

        Assert.Null(await host.Context.GetAsync(entry.Id));
        Assert.DoesNotContain(host.Storage.Raw.Keys, key => key == $"context/{entry.Id}.json");
        Assert.Contains(await host.Activity.GetByTargetAsync(ticket.Id, ProjectItemType.Ticket), a => a.ActivityType == ActivityTypes.TicketDeleted);
    }
}
