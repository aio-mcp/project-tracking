using ProjectManagement.Sdk.Abstractions;
using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Sdk.Services;

/// <summary>
/// Default ticket workflow. With no explicit transition map every transition is permitted, keeping the
/// domain usable across professions and workflows. Supply a map to restrict transitions.
/// </summary>
public sealed class DefaultTicketWorkflow : ITicketWorkflow
{
    private readonly IReadOnlyDictionary<TicketStatus, IReadOnlySet<TicketStatus>>? _allowed;

    public DefaultTicketWorkflow(IReadOnlyDictionary<TicketStatus, IReadOnlyCollection<TicketStatus>>? allowedTransitions = null)
    {
        if (allowedTransitions is not null)
        {
            _allowed = allowedTransitions.ToDictionary(
                pair => pair.Key,
                pair => (IReadOnlySet<TicketStatus>)pair.Value.ToHashSet());
        }
    }

    public bool CanTransition(TicketStatus from, TicketStatus to)
    {
        if (from == to)
        {
            return true;
        }

        if (_allowed is null)
        {
            return true;
        }

        return _allowed.TryGetValue(from, out var targets) && targets.Contains(to);
    }

    public IReadOnlyCollection<TicketStatus> GetAllowedTransitions(TicketStatus from)
    {
        if (_allowed is null)
        {
            return Enum.GetValues<TicketStatus>();
        }

        return _allowed.TryGetValue(from, out var targets) ? targets.ToList() : [];
    }
}

/// <summary>
/// Default epic progress calculation: completed tickets divided by all non-cancelled tickets in the epic.
/// Replace with a custom <see cref="IEpicProgressCalculator"/> for weighted or domain-specific calculations.
/// </summary>
public sealed class DefaultEpicProgressCalculator : IEpicProgressCalculator
{
    public EpicProgress Calculate(Epic epic, IReadOnlyList<Ticket> tickets, DateTimeOffset calculatedAt)
    {
        ArgumentNullException.ThrowIfNull(epic);
        ArgumentNullException.ThrowIfNull(tickets);

        var completed = tickets.Count(ticket => ticket.Status == TicketStatus.Completed);
        var cancelled = tickets.Count(ticket => ticket.Status == TicketStatus.Cancelled);
        var denominator = tickets.Count - cancelled;
        var progress = denominator <= 0
            ? 0
            : Math.Round(completed * 100.0 / denominator, 2, MidpointRounding.AwayFromZero);

        return new EpicProgress
        {
            EpicId = epic.Id,
            EpicTitle = epic.Title,
            Status = epic.Status,
            TicketCount = tickets.Count,
            CompletedTicketCount = completed,
            InProgressTicketCount = tickets.Count(ticket => ticket.Status == TicketStatus.InProgress),
            BlockedTicketCount = tickets.Count(ticket => ticket.Status == TicketStatus.Blocked),
            CancelledTicketCount = cancelled,
            ProgressPercent = progress,
            CalculatedAt = calculatedAt
        };
    }
}
