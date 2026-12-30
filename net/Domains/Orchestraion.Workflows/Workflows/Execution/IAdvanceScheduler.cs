using Microsoft.Extensions.DependencyInjection;
using Wolverine;

namespace Orchestraion.Workflows.Execution;

public interface IAdvanceScheduler
{
    Task Schedule(AdvanceWorkflowExecution message, TimeSpan delay);
}

/// <summary>
/// Schedules delayed <see cref="AdvanceWorkflowExecution"/> messages via Wolverine.
/// Resolves <see cref="IMessageBus"/> per call so it can be registered as a singleton.
/// </summary>
public sealed class WolverineAdvanceScheduler(IServiceScopeFactory scopes) : IAdvanceScheduler
{
    public async Task Schedule(AdvanceWorkflowExecution message, TimeSpan delay)
    {
        await using var scope = scopes.CreateAsyncScope();
        var bus = scope.ServiceProvider.GetRequiredService<IMessageBus>();
        await bus.ScheduleAsync(message, delay).ConfigureAwait(false);
    }
}
