using ProjectManagement.Plugin.Skills;

namespace ProjectManagement.Plugin;

/// <summary>Metadata for the project-management task category contributed to AIO-MCP discovery.</summary>
public static class ProjectManagementCategory
{
    public const string Id = ProjectManagementCapabilityIds.Category;

    public static AIO.Sdk.Categories.TaskCategoryDescriptor Describe() => new()
    {
        Id = Id,
        Name = "Project Management & Work Tracking",
        Description =
            "General-purpose, profession-agnostic project management and AI work tracking: manage projects, epics, tickets and subtasks; " +
            "maintain structured persistent ticket context; record comments, status messages, resources, dependencies and append-only activity history; " +
            "search across work; and follow research, software engineering and general workflow skills. Ticket-centric continuity for any kind of work.",
        Tags =
        [
            "project", "project-management", "work-tracking", "tickets", "epics", "subtasks", "context", "task-management",
            "dependencies", "comments", "status", "resources", "activity", "research", "workflow", "progress", "tracking"
        ],
        Capabilities = ProjectManagementCapabilityIds.All,
        Skills = ProjectManagementSkillCatalog.AllIds,
        Examples =
        [
            "Create a project and break this work into epics, tickets and subtasks",
            "Pick up the next ticket: retrieve its context, comments, resources and dependencies",
            "Record this research finding and decision on the ticket",
            "Track a non-software project with measurements, documents and status updates",
            "Search across projects, tickets and context for related work"
        ]
    };
}
