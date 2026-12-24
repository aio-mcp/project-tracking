using System.Text.Json;
using System.Text.Json.Nodes;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Skills;
using ProjectManagement.Sdk.Domain;

namespace ProjectManagement.Plugin.Tests;

public class PluginRegistrationTests
{
    private static PluginBuilder BuildPlugin()
    {
        var builder = new PluginBuilder();
        new ProjectManagementPlugin().Configure(builder);
        return builder;
    }

    [Fact]
    public void Configure_RegistersCategoryNineCapabilitiesAndFourSkills()
    {
        var builder = BuildPlugin();

        var category = Assert.Single(builder.Categories).Descriptor;
        Assert.Equal(ProjectManagementCapabilityIds.Category, category.Id);
        Assert.Equal("Project Management & Work Tracking", category.Name);
        Assert.False(string.IsNullOrWhiteSpace(category.Description));
        Assert.Equal(ProjectManagementCapabilityIds.All, category.Capabilities);
        Assert.Equal(ProjectManagementSkillCatalog.AllIds, category.Skills);
        Assert.NotEmpty(category.Tags);
        Assert.NotEmpty(category.Examples);

        Assert.Equal(ProjectManagementCapabilityIds.All, builder.Capabilities.Select(c => c.Descriptor.Id));
        Assert.Equal(ProjectManagementSkillCatalog.AllIds, builder.Skills.Select(s => s.Descriptor.Id));
        Assert.Empty(builder.FileTypes);
        Assert.Empty(builder.FileHandlers);
        Assert.Empty(builder.Enrichers);
        Assert.Empty(builder.ContextProviders);
        Assert.Empty(builder.Tools);
        Assert.Empty(builder.Resources);
    }

    [Fact]
    public void CapabilityDescriptors_AreCompleteAndConsistent()
    {
        var builder = BuildPlugin();
        var skillIds = builder.Skills.Select(s => s.Descriptor.Id).ToHashSet(StringComparer.Ordinal);
        var readOnly = new HashSet<string>(StringComparer.Ordinal) { ProjectManagementCapabilityIds.Activity, ProjectManagementCapabilityIds.Search };

        foreach (var registration in builder.Capabilities)
        {
            var descriptor = registration.Descriptor;
            Assert.StartsWith("project-management.", descriptor.Id);
            Assert.False(string.IsNullOrWhiteSpace(descriptor.Name));
            Assert.False(string.IsNullOrWhiteSpace(descriptor.Description));
            Assert.Equal("1.0.0", descriptor.Version);
            Assert.Contains(ProjectManagementCapabilityIds.Category, descriptor.Categories);
            Assert.NotEmpty(descriptor.Tags);
            Assert.NotEmpty(descriptor.Inputs);
            Assert.NotEmpty(descriptor.Outputs);
            Assert.Contains(AioPermission.FileSystemRead, descriptor.Permissions);
            if (readOnly.Contains(descriptor.Id))
            {
                Assert.DoesNotContain(AioPermission.FileSystemWrite, descriptor.Permissions);
            }
            else
            {
                Assert.Contains(AioPermission.FileSystemWrite, descriptor.Permissions);
            }

            Assert.NotNull(descriptor.InputSchema);
            using var schema = JsonDocument.Parse(descriptor.InputSchema!.ToJsonString());
            Assert.Equal("object", schema.RootElement.GetProperty("type").GetString());
            var properties = schema.RootElement.GetProperty("properties");
            Assert.True(properties.TryGetProperty("action", out var actionProperty));
            Assert.Equal(JsonValueKind.Array, actionProperty.GetProperty("enum").ValueKind);
            Assert.NotEmpty(actionProperty.GetProperty("enum").EnumerateArray());
            Assert.Equal("action", schema.RootElement.GetProperty("required")[0].GetString());
            Assert.False(schema.RootElement.GetProperty("additionalProperties").GetBoolean());

            Assert.NotEmpty(descriptor.Skills);
            Assert.All(descriptor.Skills, skillId => Assert.Contains(skillId, skillIds));
        }
    }

    [Fact]
    public void SkillDescriptors_HaveInstructionsDependenciesAndDomainAppropriateCategories()
    {
        var builder = BuildPlugin();
        var capabilityIds = builder.Capabilities.Select(c => c.Descriptor.Id).ToHashSet(StringComparer.Ordinal);
        var skills = builder.Skills.Select(s => s.Descriptor).ToList();

        Assert.Equal(4, skills.Count);
        Assert.Equal(skills.Count, skills.Select(s => s.Id).Distinct().Count());
        foreach (var skill in skills)
        {
            Assert.False(string.IsNullOrWhiteSpace(skill.Name));
            Assert.True(skill.Description.Length > 80);
            Assert.True(skill.Instructions.Length > 1500, $"Skill '{skill.Id}' instructions are unexpectedly short.");
            Assert.Equal("1.0.0", skill.Version);
            Assert.NotEmpty(skill.Categories);
            Assert.NotEmpty(skill.Examples);
            Assert.NotEmpty(skill.WorkflowGuidance);
            Assert.NotEmpty(skill.RequiredCapabilities);
            Assert.All(skill.RequiredCapabilities, id => Assert.Contains(id, capabilityIds));
            Assert.All(skill.RecommendedCapabilities, id => Assert.Contains(id, capabilityIds));
        }

        var core = skills.Single(s => s.Id == ProjectManagementSkillCatalog.CoreSkillId);
        Assert.Contains("Starting work", core.Instructions);
        Assert.Contains("Finishing work", core.Instructions);
        Assert.Contains("Do not mark work complete", core.Instructions);
        Assert.Contains("overview", core.Instructions);

        var context = skills.Single(s => s.Id == ProjectManagementSkillCatalog.ContextSkillId);
        Assert.Contains("Research loop", context.Instructions);
        Assert.Contains("Software implementation loop", context.Instructions);
        Assert.Contains("General work loop", context.Instructions);
        Assert.Contains("Context", context.Instructions);
        Assert.Contains(ProjectManagementCapabilityIds.Context, context.RequiredCapabilities);
        Assert.Contains(ProjectManagementCapabilityIds.Ticket, context.RequiredCapabilities);

        var software = skills.Single(s => s.Id == ProjectManagementSkillCatalog.SoftwareWorkflowSkillId);
        Assert.Contains("software-engineering", software.Categories);
        Assert.Contains("VCS", software.Instructions);
        Assert.Contains("optional", software.Instructions, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("feature/<ticket-id>", software.Instructions);
        Assert.Contains("bugfix/<ticket-id>", software.Instructions);
        Assert.Contains("hotfix/<ticket-id>", software.Instructions);
        Assert.Contains("refactor/<ticket-id>", software.Instructions);
        Assert.Contains("source-file", software.Instructions);
        Assert.Contains("commit", software.Instructions, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("TestResult", software.Instructions);
        Assert.All(software.RequiredCapabilities, id => Assert.StartsWith("project-management.", id));
        Assert.DoesNotContain("vcs", software.RequiredCapabilities);

        var general = skills.Single(s => s.Id == ProjectManagementSkillCatalog.GeneralWorkflowSkillId);
        Assert.DoesNotContain("software-engineering", general.Categories);
        Assert.Contains("profession-agnostic", general.Instructions, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Measurement", general.Instructions);
        Assert.Contains("research", general.Categories);
        Assert.All(general.RequiredCapabilities, id => Assert.StartsWith("project-management.", id));
    }

    [Fact]
    public void Manifest_MatchesRegistrationAndResolvesEntryPoint()
    {
        var manifestPath = Path.Combine(AppContext.BaseDirectory, "aio.plugin.json");
        Assert.True(File.Exists(manifestPath), $"Manifest not found at {manifestPath}.");
        using var document = JsonDocument.Parse(File.ReadAllText(manifestPath));
        var root = document.RootElement;

        Assert.Equal("aio.project-management", root.GetProperty("id").GetString());
        Assert.Equal("AIO Project Management", root.GetProperty("name").GetString());
        Assert.Equal("1.0.0", root.GetProperty("version").GetString());
        Assert.Equal("1.0.0", root.GetProperty("sdkVersion").GetString());
        Assert.Equal("aio-plugins", root.GetProperty("publisher").GetString());
        Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("description").GetString()));

        var entryAssembly = root.GetProperty("entryAssembly").GetString()!;
        var entryTypeName = root.GetProperty("entryType").GetString()!;
        Assert.Equal("ProjectManagement.Plugin.dll", entryAssembly);
        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, entryAssembly)), "Entry assembly must sit beside the manifest.");
        Assert.Equal(typeof(ProjectManagementPlugin).FullName, entryTypeName);
        var pluginType = typeof(ProjectManagementPlugin).Assembly.GetType(entryTypeName);
        Assert.NotNull(pluginType);
        Assert.True(typeof(IAioPlugin).IsAssignableFrom(pluginType));

        var permissions = root.GetProperty("permissions").EnumerateArray().Select(value => value.GetString()).ToList();
        Assert.Equal(["FileSystemRead", "FileSystemWrite"], permissions);

        var builder = BuildPlugin();
        var contributions = root.GetProperty("contributions");
        Assert.Equal([ProjectManagementCapabilityIds.Category], contributions.GetProperty("categories").EnumerateArray().Select(v => v.GetString()));
        Assert.Equal(builder.Capabilities.Select(c => c.Descriptor.Id), contributions.GetProperty("capabilities").EnumerateArray().Select(v => v.GetString()));
        Assert.Equal(builder.Skills.Select(s => s.Descriptor.Id), contributions.GetProperty("skills").EnumerateArray().Select(v => v.GetString()));
    }

    [Fact]
    public void SdkAssembly_IsIndependentOfAioSdkAndPlugin()
    {
        var sdkAssembly = typeof(Project).Assembly;
        Assert.StartsWith("ProjectManagement.Sdk", sdkAssembly.GetName().Name);
        Assert.DoesNotContain(sdkAssembly.GetReferencedAssemblies(), reference =>
            reference.Name is not null
            && (reference.Name.Contains("AIO", StringComparison.OrdinalIgnoreCase)
                || reference.Name.Contains("ProjectManagement.Plugin", StringComparison.OrdinalIgnoreCase)));
        Assert.DoesNotContain(sdkAssembly.GetReferencedAssemblies(), reference =>
            reference.Name is not null && reference.Name.Contains("FileSystem", StringComparison.OrdinalIgnoreCase));
    }
}
