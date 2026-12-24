using AIO.Sdk;
using ProjectManagement.Plugin.Capabilities;
using ProjectManagement.Plugin.Skills;

namespace ProjectManagement.Plugin;

/// <summary>
/// Entry point for the AIO Project Management plugin. Registers the project-management category,
/// nine grouped capabilities and four workflow skills.
/// </summary>
public sealed class ProjectManagementPlugin : IAioPlugin
{
    public void Configure(IPluginBuilder builder)
    {
        builder
            .AddCategory(ProjectManagementCategory.Describe())
            .AddCapability<ProjectCapability>()
            .AddCapability<EpicCapability>()
            .AddCapability<TicketCapability>()
            .AddCapability<ContextCapability>()
            .AddCapability<CommentCapability>()
            .AddCapability<StatusMessageCapability>()
            .AddCapability<ResourceCapability>()
            .AddCapability<ActivityCapability>()
            .AddCapability<SearchCapability>();

        foreach (var skill in ProjectManagementSkillCatalog.DescribeAll())
        {
            builder.AddSkill(skill);
        }
    }
}
