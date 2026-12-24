using ProjectManagement.Sdk.Contracts;
using ProjectManagement.Sdk.Domain;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Sdk.Tests;

public class SubtaskDependencyTests
{
    [Fact]
    public async Task CreateSubtask_InheritsProjectAndEpic_AndReturnsCompleteNestedHierarchy()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var epic = await host.CreateEpicAsync(project.Id, "Programme");
        var root = await host.CreateTicketAsync(project.Id, "Root", epicId: epic.Id);

        var child = await host.Tickets.CreateSubtaskAsync(root.Id, new CreateTicketRequest { Title = "Child" });
        Assert.Equal(root.Id, child.ParentTicketId);
        Assert.Equal(project.Id, child.ProjectId);
        Assert.Equal(epic.Id, child.EpicId);

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var grandchild = await host.Tickets.CreateSubtaskAsync(child.Id, new CreateTicketRequest { Title = "Grandchild", Priority = Priority.High });
        Assert.Equal(child.Id, grandchild.ParentTicketId);
        Assert.Equal(epic.Id, grandchild.EpicId);

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var greatGrandchild = await host.Tickets.CreateSubtaskAsync(grandchild.Id, new CreateTicketRequest { Title = "Great grandchild" });

        host.Time.Advance(TimeSpan.FromMinutes(1));
        var sibling = await host.Tickets.CreateSubtaskAsync(root.Id, new CreateTicketRequest { Title = "Sibling" });

        var all = await host.Tickets.GetSubtasksAsync(root.Id);
        Assert.Equal(4, all.Count);
        Assert.Equal([child.Id, sibling.Id, grandchild.Id, greatGrandchild.Id], all.Select(t => t.Id));
        Assert.DoesNotContain(all, t => t.Id == root.Id);
        Assert.Equal(root.Id, all.Single(t => t.Id == child.Id).ParentTicketId);
        Assert.Equal(child.Id, all.Single(t => t.Id == grandchild.Id).ParentTicketId);
        Assert.Equal(grandchild.Id, all.Single(t => t.Id == greatGrandchild.Id).ParentTicketId);
        Assert.Equal(root.Id, all.Single(t => t.Id == sibling.Id).ParentTicketId);

        var fromChild = await host.Tickets.GetSubtasksAsync(child.Id);
        Assert.Equal([grandchild.Id, greatGrandchild.Id], fromChild.Select(t => t.Id));

        var activity = await host.Activity.GetByTargetAsync(root.Id, ProjectItemType.Ticket);
        Assert.Equal(2, activity.Count(entry => entry.ActivityType == ActivityTypes.TicketSubtaskCreated));

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Tickets.CreateSubtaskAsync("tkt_missing", new CreateTicketRequest { Title = "Orphan" }));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Tickets.GetSubtasksAsync("tkt_missing"));
    }

    [Fact]
    public async Task CreateSubtask_ValidatesProjectAndParentAndSupportsEpicOverride()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var otherProject = await host.CreateProjectAsync("Other");
        var epic = await host.CreateEpicAsync(project.Id, "Epic");
        var root = await host.CreateTicketAsync(project.Id, "Root", epicId: epic.Id);
        var otherTicket = await host.CreateTicketAsync(otherProject.Id, "Other ticket");

        var mismatch = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Tickets.CreateSubtaskAsync(root.Id, new CreateTicketRequest { ProjectId = otherProject.Id, Title = "Child" }));
        Assert.Equal("validation_failed", mismatch.ErrorCode);

        var parentMismatch = await Assert.ThrowsAsync<ValidationException>(() =>
            host.Tickets.CreateSubtaskAsync(root.Id, new CreateTicketRequest { Title = "Child", ParentTicketId = otherTicket.Id }));
        Assert.Equal("validation_failed", parentMismatch.ErrorCode);

        var epic2 = await host.CreateEpicAsync(project.Id, "Second epic");
        var withOverride = await host.Tickets.CreateSubtaskAsync(root.Id, new CreateTicketRequest { Title = "Child", EpicId = epic2.Id });
        Assert.Equal(epic2.Id, withOverride.EpicId);
        Assert.Equal(root.Id, withOverride.ParentTicketId);
    }

    [Fact]
    public async Task ParentRelationships_PreventCyclesAndSupportReparentingAndDetaching()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var a = await host.CreateTicketAsync(project.Id, "A");
        var b = await host.Tickets.CreateSubtaskAsync(a.Id, new CreateTicketRequest { Title = "B" });
        var c = await host.Tickets.CreateSubtaskAsync(b.Id, new CreateTicketRequest { Title = "C" });

        var selfParent = await Assert.ThrowsAsync<CircularReferenceException>(() => host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = a.Id,
            ParentTicketId = a.Id
        }));
        Assert.Equal("circular_reference", selfParent.ErrorCode);

        var cycleToChild = await Assert.ThrowsAsync<CircularReferenceException>(() => host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = a.Id,
            ParentTicketId = c.Id
        }));
        Assert.Equal("circular_reference", cycleToChild.ErrorCode);

        var cycleToDescendant = await Assert.ThrowsAsync<CircularReferenceException>(() => host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = a.Id,
            ParentTicketId = b.Id
        }));
        Assert.Equal("circular_reference", cycleToDescendant.ErrorCode);

        var detached = await host.Tickets.UpdateAsync(new UpdateTicketRequest { TicketId = b.Id, ClearParentTicketId = true });
        Assert.Null(detached.ParentTicketId);
        Assert.Equal(b.Id, (await host.Tickets.GetAsync(c.Id))!.ParentTicketId);

        var reparented = await host.Tickets.UpdateAsync(new UpdateTicketRequest { TicketId = c.Id, ParentTicketId = a.Id });
        Assert.Equal(a.Id, reparented.ParentTicketId);
        Assert.Equal([c.Id], (await host.Tickets.GetSubtasksAsync(a.Id)).Select(t => t.Id));
        Assert.Empty(await host.Tickets.GetSubtasksAsync(b.Id));

        var clearConflict = await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = c.Id,
            ClearParentTicketId = true,
            ParentTicketId = a.Id
        }));
        Assert.Equal("validation_failed", clearConflict.ErrorCode);

        var otherProject = await host.CreateProjectAsync("Other");
        var foreign = await host.CreateTicketAsync(otherProject.Id, "Foreign");
        var crossProject = await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.UpdateAsync(new UpdateTicketRequest
        {
            TicketId = a.Id,
            ParentTicketId = foreign.Id
        }));
        Assert.Equal("validation_failed", crossProject.ErrorCode);
    }

    [Fact]
    public async Task DeleteSubtask_CascadesItsOwnHierarchyAndRelatedData()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var root = await host.CreateTicketAsync(project.Id, "Root");
        var doomed = await host.Tickets.CreateSubtaskAsync(root.Id, new CreateTicketRequest { Title = "Doomed" });
        var grandchild = await host.Tickets.CreateSubtaskAsync(doomed.Id, new CreateTicketRequest { Title = "Grandchild" });
        var sibling = await host.Tickets.CreateSubtaskAsync(root.Id, new CreateTicketRequest { Title = "Sibling" });
        var context = await host.AddContextAsync(doomed.Id, "Doomed context");
        var comment = await host.AddCommentAsync(grandchild.Id, ProjectItemType.Ticket, "Grandchild comment");

        await host.Tickets.DeleteAsync(doomed.Id);

        Assert.Null(await host.Tickets.GetAsync(doomed.Id));
        Assert.Null(await host.Tickets.GetAsync(grandchild.Id));
        Assert.NotNull(await host.Tickets.GetAsync(root.Id));
        Assert.NotNull(await host.Tickets.GetAsync(sibling.Id));
        Assert.DoesNotContain(host.Storage.Raw.Keys, key => key.Contains(context.Id, StringComparison.Ordinal) || key.Contains(comment.Id, StringComparison.Ordinal));
        Assert.Contains(await host.Activity.GetByTargetAsync(grandchild.Id, ProjectItemType.Ticket), entry => entry.ActivityType == ActivityTypes.TicketDeleted);
    }

    [Fact]
    public async Task Dependencies_AddRemoveAndIdempotentBehavior()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var a = await host.CreateTicketAsync(project.Id, "A");
        var b = await host.CreateTicketAsync(project.Id, "B");
        var otherProject = await host.CreateProjectAsync("Other");
        var foreign = await host.CreateTicketAsync(otherProject.Id, "Foreign");

        var withDependency = await host.Tickets.AddDependencyAsync(a.Id, b.Id);
        Assert.Equal([b.Id], withDependency.Dependencies);
        Assert.Empty((await host.Tickets.GetAsync(b.Id))!.Dependencies);

        var activity = await host.Activity.GetByTargetAsync(a.Id, ProjectItemType.Ticket);
        Assert.Single(activity, entry => entry.ActivityType == ActivityTypes.TicketDependencyAdded);

        var at = withDependency.UpdatedAt;
        host.Time.Advance(TimeSpan.FromMinutes(1));
        var duplicate = await host.Tickets.AddDependencyAsync(a.Id, b.Id);
        Assert.Equal([b.Id], duplicate.Dependencies);
        Assert.Equal(at, duplicate.UpdatedAt);
        Assert.Single(await host.Activity.GetByTargetAsync(a.Id, ProjectItemType.Ticket), entry => entry.ActivityType == ActivityTypes.TicketDependencyAdded);

        var removed = await host.Tickets.RemoveDependencyAsync(a.Id, b.Id);
        Assert.Empty(removed.Dependencies);
        Assert.Single(await host.Activity.GetByTargetAsync(a.Id, ProjectItemType.Ticket), entry => entry.ActivityType == ActivityTypes.TicketDependencyRemoved);

        var removeAgain = await host.Tickets.RemoveDependencyAsync(a.Id, b.Id);
        Assert.Empty(removeAgain.Dependencies);
        Assert.Single(await host.Activity.GetByTargetAsync(a.Id, ProjectItemType.Ticket), entry => entry.ActivityType == ActivityTypes.TicketDependencyRemoved);

        var self = await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.AddDependencyAsync(a.Id, a.Id));
        Assert.Equal("validation_failed", self.ErrorCode);

        var crossProject = await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.AddDependencyAsync(a.Id, foreign.Id));
        Assert.Equal("validation_failed", crossProject.ErrorCode);

        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Tickets.AddDependencyAsync(a.Id, "tkt_missing"));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Tickets.AddDependencyAsync("tkt_missing", b.Id));
        await Assert.ThrowsAsync<EntityNotFoundException>(() => host.Tickets.RemoveDependencyAsync("tkt_missing", b.Id));
    }

    [Fact]
    public async Task Dependencies_PreventCircularChains()
    {
        var host = new SdkTestHost();
        var project = await host.CreateProjectAsync();
        var a = await host.CreateTicketAsync(project.Id, "A");
        var b = await host.CreateTicketAsync(project.Id, "B");
        var c = await host.CreateTicketAsync(project.Id, "C");
        var d = await host.CreateTicketAsync(project.Id, "D");

        await host.Tickets.AddDependencyAsync(a.Id, b.Id); // A depends on B
        await host.Tickets.AddDependencyAsync(b.Id, c.Id); // B depends on C

        var directCycle = await Assert.ThrowsAsync<CircularReferenceException>(() => host.Tickets.AddDependencyAsync(c.Id, a.Id));
        Assert.Equal("circular_reference", directCycle.ErrorCode);

        var twoNodeCycle = await Assert.ThrowsAsync<CircularReferenceException>(() => host.Tickets.AddDependencyAsync(c.Id, b.Id));
        Assert.Equal("circular_reference", twoNodeCycle.ErrorCode);

        var selfCycle = await Assert.ThrowsAsync<ValidationException>(() => host.Tickets.AddDependencyAsync(c.Id, c.Id));
        Assert.Equal("validation_failed", selfCycle.ErrorCode);

        var chain = await host.Tickets.AddDependencyAsync(d.Id, a.Id);
        Assert.Equal([a.Id], chain.Dependencies);
        var chain2 = await host.Tickets.AddDependencyAsync(d.Id, c.Id);
        Assert.Equal([a.Id, c.Id], chain2.Dependencies);

        await host.Tickets.DeleteAsync(b.Id);

        var aAfter = await host.Tickets.GetAsync(a.Id);
        Assert.NotNull(aAfter);
        Assert.Empty(aAfter!.Dependencies);
        var dAfter = await host.Tickets.GetAsync(d.Id);
        Assert.NotNull(dAfter);
        Assert.Equal([a.Id, c.Id], dAfter!.Dependencies);
        var dActivity = await host.Activity.GetByTargetAsync(d.Id, ProjectItemType.Ticket);
        Assert.DoesNotContain(dActivity, entry => entry.Description.Contains("Removed dependencies", StringComparison.Ordinal));
        var aActivity = await host.Activity.GetByTargetAsync(a.Id, ProjectItemType.Ticket);
        Assert.Contains(aActivity, entry => entry.ActivityType == ActivityTypes.TicketUpdated && entry.Description.Contains("Removed dependencies", StringComparison.Ordinal));
    }
}
