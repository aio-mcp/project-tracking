using System.Reflection;
using AIO.Sdk.Skills;

namespace ProjectManagement.Plugin.Skills;

/// <summary>Builds the four workflow skills registered by the project management plugin.</summary>
public static class ProjectManagementSkillCatalog
{
    public const string CoreSkillId = "project-management";
    public const string ContextSkillId = "project-management-context";
    public const string SoftwareWorkflowSkillId = "project-management-software-workflow";
    public const string GeneralWorkflowSkillId = "project-management-general-workflow";

    public static IReadOnlyList<string> AllIds { get; } =
    [
        CoreSkillId,
        ContextSkillId,
        SoftwareWorkflowSkillId,
        GeneralWorkflowSkillId
    ];

    public static IReadOnlyList<SkillDescriptor> DescribeAll() =>
    [
        DescribeCore(),
        DescribeContext(),
        DescribeSoftwareWorkflow(),
        DescribeGeneralWorkflow()
    ];

    private static SkillDescriptor DescribeCore() => new()
    {
        Id = CoreSkillId,
        Name = "Project Management & Work Tracking",
        Description =
            "Core lifecycle skill for the aio.project-management plugin: when and how to create projects, epics, tickets and subtasks; " +
            "manage dependencies, statuses, comments, status messages and resources; track progress; retrieve tickets; and close out work properly. " +
            "Works for any profession or project-based workflow.",
        Version = "1.0.0",
        Instructions = ReadContent("project-management.md"),
        RequiredCapabilities = ProjectManagementCapabilityIds.All,
        RecommendedCapabilities = [],
        Categories = ["project-management", "work-tracking", "project-planning", "productivity"],
        FileTypes = [],
        Examples =
        [
            "Set up project tracking for this piece of work",
            "Create an epic and break it into tickets and subtasks",
            "What should I work on next? Check the project summary and ticket overview",
            "Close out this ticket properly and record what was delivered",
            "This task depends on another one — record the dependency"
        ],
        WorkflowGuidance =
        [
            "Use when work is substantial enough to track or when the user asks about project status, tickets, epics or progress.",
            "Call project-management.ticket with action 'overview' before starting work on an existing ticket.",
            "Never mark work completed merely because a session ended; verify subtasks and outcomes first."
        ],
        References =
        [
            new SkillReference
            {
                Title = "Capability map",
                Content = "project, epic, ticket, context, comment, status, resource, activity and search capabilities under project-management.*"
            }
        ]
    };

    private static SkillDescriptor DescribeContext() => new()
    {
        Id = ContextSkillId,
        Name = "Ticket Context Management",
        Description =
            "How to maintain persistent, structured ticket context: preserving important findings, decisions and rationale, constraints, measurements, " +
            "sources, resources, outstanding questions, completed work and information needed to continue. Research, implementation and general work loops.",
        Version = "1.0.0",
        Instructions = ReadContent("project-management-context.md"),
        RequiredCapabilities = [ProjectManagementCapabilityIds.Context, ProjectManagementCapabilityIds.Ticket],
        RecommendedCapabilities = [ProjectManagementCapabilityIds.Resource, ProjectManagementCapabilityIds.Comment, ProjectManagementCapabilityIds.Activity],
        Categories = ["project-management", "context", "knowledge", "research", "documentation"],
        FileTypes = [],
        Examples =
        [
            "Record these research findings on the ticket so we do not lose them",
            "Update the decision context entry with the new rationale",
            "What do we already know about this ticket? Search its context",
            "Associate the report and dataset with the ticket context"
        ],
        WorkflowGuidance =
        [
            "Load before adding substantial context entries or when resuming a ticket whose history matters.",
            "Preserve information that materially helps continuation; do not save every interaction.",
            "Prefer updating an existing context entry over duplicating it."
        ],
        References =
        [
            new SkillReference
            {
                Title = "Context entry fields",
                Content = "type, title, content, source, importance, tags, metadata, relatedResourceIds."
            }
        ]
    };

    private static SkillDescriptor DescribeSoftwareWorkflow() => new()
    {
        Id = SoftwareWorkflowSkillId,
        Name = "Software Engineering Workflow with Tickets",
        Description =
            "Combining project-management tickets with software engineering and optional VCS capabilities: deciding when to branch, feature/bugfix/hotfix/refactor " +
            "branch conventions, associating branches, modified files, commits and resources with tickets, recording implementation decisions, test results and progress.",
        Version = "1.0.0",
        Instructions = ReadContent("project-management-software-workflow.md"),
        RequiredCapabilities =
        [
            ProjectManagementCapabilityIds.Ticket,
            ProjectManagementCapabilityIds.Context,
            ProjectManagementCapabilityIds.Resource,
            ProjectManagementCapabilityIds.Comment,
            ProjectManagementCapabilityIds.Status
        ],
        RecommendedCapabilities = [ProjectManagementCapabilityIds.Epic, ProjectManagementCapabilityIds.Activity, ProjectManagementCapabilityIds.Search],
        Categories = ["project-management", "software-engineering", "vcs", "git", "development"],
        FileTypes = [".cs", ".ts", ".tsx", ".js", ".jsx", ".py", ".java", ".kt", ".go", ".rs", ".rb", ".php", ".swift", ".cpp", ".c", ".h", ".fs", ".vue", ".svelte"],
        Examples =
        [
            "Start implementing this ticket on a feature branch and record it",
            "Associate the modified files, commit and test results with the ticket",
            "Should this bug fix get a bugfix branch?",
            "Wrap up the implementation ticket and record verification"
        ],
        WorkflowGuidance =
        [
            "Activate only for software engineering work involving source code or repositories.",
            "VCS integration is optional: detect available VCS capabilities and skip VCS operations if none are installed.",
            "Load relevant VCS skills when available; keep the ticket as the source of truth."
        ],
        References =
        [
            new SkillReference
            {
                Title = "Branch naming conventions",
                Content = "feature/<ticket-id>-<description>, bugfix/<ticket-id>-<description>, hotfix/<ticket-id>-<description>, refactor/<ticket-id>-<description>"
            }
        ]
    };

    private static SkillDescriptor DescribeGeneralWorkflow() => new()
    {
        Id = GeneralWorkflowSkillId,
        Name = "General Research & Real-World Work Tracking",
        Description =
            "Profession-agnostic workflow for research, fieldwork, trades, design, operations, maintenance and other non-software work: capturing observations, " +
            "measurements, materials, documents, decisions, constraints and deliverables as ticket context and resources without imposing software terminology.",
        Version = "1.0.0",
        Instructions = ReadContent("project-management-general-workflow.md"),
        RequiredCapabilities =
        [
            ProjectManagementCapabilityIds.Project,
            ProjectManagementCapabilityIds.Epic,
            ProjectManagementCapabilityIds.Ticket,
            ProjectManagementCapabilityIds.Context,
            ProjectManagementCapabilityIds.Resource,
            ProjectManagementCapabilityIds.Status,
            ProjectManagementCapabilityIds.Comment
        ],
        RecommendedCapabilities = [ProjectManagementCapabilityIds.Activity, ProjectManagementCapabilityIds.Search],
        Categories = ["project-management", "research", "general-work", "fieldwork", "operations", "trades", "design"],
        FileTypes = [".csv", ".md", ".txt"],
        Examples =
        [
            "Track this field research study, its measurements and documents",
            "Organise this renovation project into phases, tasks and dependencies",
            "Record the site observations and material choices for this job",
            "Coordinate an event using tickets, resources and status updates"
        ],
        WorkflowGuidance =
        [
            "Use for non-software work or whenever domain entities do not fit software categories.",
            "Use custom ticket types, context types, resource types and metadata freely.",
            "Measurements and observations should carry units, conditions and sources."
        ],
        References =
        [
            new SkillReference
            {
                Title = "Non-software resource examples",
                Content = "document, image, dataset, measurement-record, design-file, drawing, deliverable, reference, report, url."
            }
        ]
    };

    private static string ReadContent(string fileName)
    {
        var assembly = typeof(ProjectManagementSkillCatalog).Assembly;
        var resourceName = assembly
            .GetManifestResourceNames()
            .FirstOrDefault(name => name.EndsWith("Skills.Content." + fileName, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"Embedded skill content '{fileName}' was not found.");

        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded skill content '{fileName}' could not be opened.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
