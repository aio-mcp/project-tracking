namespace ProjectManagement.Plugin;

/// <summary>Stable capability and category identifiers contributed by the project management plugin.</summary>
public static class ProjectManagementCapabilityIds
{
    public const string Category = "project-management";

    public const string Project = "project-management.project";
    public const string Epic = "project-management.epic";
    public const string Ticket = "project-management.ticket";
    public const string Context = "project-management.context";
    public const string Comment = "project-management.comment";
    public const string Status = "project-management.status";
    public const string Resource = "project-management.resource";
    public const string Activity = "project-management.activity";
    public const string Search = "project-management.search";

    public static IReadOnlyList<string> All { get; } =
    [
        Project,
        Epic,
        Ticket,
        Context,
        Comment,
        Status,
        Resource,
        Activity,
        Search
    ];
}
