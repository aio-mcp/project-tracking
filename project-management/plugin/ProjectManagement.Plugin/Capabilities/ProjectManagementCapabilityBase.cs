using System.Text.Json;
using AIO.Sdk;
using AIO.Sdk.Capabilities;
using ProjectManagement.Plugin.Infrastructure;
using ProjectManagement.Sdk.Exceptions;

namespace ProjectManagement.Plugin.Capabilities;

/// <summary>
/// Base class for grouped project-management capabilities. Performs argument parsing, service
/// resolution and stable error mapping; subclasses only translate actions into SDK service calls.
/// </summary>
public abstract class ProjectManagementCapabilityBase : ICapability
{
    private readonly Func<IPluginContext, ProjectManagementSystem> _systems;

    protected ProjectManagementCapabilityBase()
        : this(ProjectManagementSystemHost.Get)
    {
    }

    protected ProjectManagementCapabilityBase(Func<IPluginContext, ProjectManagementSystem> systems)
    {
        _systems = systems ?? throw new ArgumentNullException(nameof(systems));
    }

    public abstract CapabilityDescriptor Describe();

    public async Task<CapabilityResult> ExecuteAsync(CapabilityInvocation invocation, CancellationToken cancellationToken)
    {
        try
        {
            var input = new CapabilityInput(invocation);
            var action = input.RequireString("action");
            var system = _systems(invocation.Services);
            return await ExecuteActionAsync(action, input, invocation, system, cancellationToken).ConfigureAwait(false);
        }
        catch (CapabilityInputException exception)
        {
            return CapabilityResult.Fail(exception.Message, "invalid_arguments");
        }
        catch (ProjectManagementException exception)
        {
            return CapabilityResult.Fail(exception.Message, exception.ErrorCode);
        }
        catch (JsonException exception)
        {
            return CapabilityResult.Fail($"Invalid JSON argument: {exception.Message}", "invalid_arguments");
        }
        catch (ArgumentException exception)
        {
            return CapabilityResult.Fail(exception.Message, "invalid_arguments");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return CapabilityResult.Fail("Operation was cancelled.", "cancelled");
        }
        catch (UnauthorizedAccessException exception)
        {
            return CapabilityResult.Fail(exception.Message, "permission_denied");
        }
        catch (IOException exception)
        {
            return CapabilityResult.Fail(exception.Message, "storage_error");
        }
        catch (Exception exception)
        {
            return CapabilityResult.Fail($"Unexpected error: {exception.Message}", "internal_error");
        }
    }

    protected abstract Task<CapabilityResult> ExecuteActionAsync(
        string action,
        CapabilityInput input,
        CapabilityInvocation invocation,
        ProjectManagementSystem system,
        CancellationToken cancellationToken);

    protected static string NormalizeAction(string action) =>
        new(action.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());

    protected static CapabilityInputException UnsupportedAction(string capabilityId, string action, params string[] validActions) =>
        new($"Unsupported action '{action}' for {capabilityId}. Valid actions: {string.Join(", ", validActions)}.");
}
