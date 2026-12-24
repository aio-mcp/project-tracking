namespace ProjectManagement.Sdk.Domain;

/// <summary>Aggregated status snapshot for a project.</summary>
public sealed record ProjectSummary
{
    public required Project Project { get; init; }
    public int EpicCount { get; init; }
    public int TicketCount { get; init; }
    public int CompletedTicketCount { get; init; }
    public int InProgressTicketCount { get; init; }
    public int BlockedTicketCount { get; init; }
    public int CancelledTicketCount { get; init; }
    public int SubtaskCount { get; init; }
    public IReadOnlyDictionary<string, int> TicketsByStatus { get; init; } = new Dictionary<string, int>();
    public IReadOnlyDictionary<string, int> EpicsByStatus { get; init; } = new Dictionary<string, int>();
    public double ProgressPercent { get; init; }
    public int ContextCount { get; init; }
    public int CommentCount { get; init; }
    public int StatusMessageCount { get; init; }
    public int ResourceCount { get; init; }
    public int ActivityCount { get; init; }
    public DateTimeOffset GeneratedAt { get; init; }
}

/// <summary>Progress snapshot for an epic, derived from its associated tickets.</summary>
public sealed record EpicProgress
{
    public required string EpicId { get; init; }
    public required string EpicTitle { get; init; }
    public TicketStatus Status { get; init; }
    public int TicketCount { get; init; }
    public int CompletedTicketCount { get; init; }
    public int InProgressTicketCount { get; init; }
    public int BlockedTicketCount { get; init; }
    public int CancelledTicketCount { get; init; }
    public double ProgressPercent { get; init; }
    public DateTimeOffset CalculatedAt { get; init; }
}
