using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Sdk.Abstractions;

/// <summary>
/// Configurable ticket status workflow. The default implementation permits all transitions;
/// consumers can supply a restricted transition map to enforce a stricter process.
/// </summary>
public interface ITicketWorkflow
{
    bool CanTransition(TicketStatus from, TicketStatus to);
    IReadOnlyCollection<TicketStatus> GetAllowedTransitions(TicketStatus from);
}

/// <summary>
/// Pluggable calculator for epic progress. The default implementation uses completed / (non-cancelled) tickets.
/// </summary>
public interface IEpicProgressCalculator
{
    EpicProgress Calculate(Epic epic, IReadOnlyList<Ticket> tickets, DateTimeOffset calculatedAt);
}
