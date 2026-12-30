using Microsoft.Extensions.DependencyInjection;
using Wolverine;

namespace Orchestraion.DelegateWorkflow.Execution;

public interface IDelegateAdvanceScheduler
{
    Task Schedule(AdvanceDelegateWorkflowExecution message, TimeSpan delay);
}

/// <summary>
/// Schedules delayed <see cref="AdvanceDelegateWorkflowExecution"/> messages via Wolverine.
/// Resolves <see cref="IMessageBus"/> per call so it can be registered as a singleton.
/// </summary>
public sealed class WolverineDelegateAdvanceScheduler(IServiceScopeFactory scopes) : IDelegateAdvanceScheduler
{
    public async Task Schedule(AdvanceDelegateWorkflowExecution message, TimeSpan delay)
    {
        await using var scope = scopes.CreateAsyncScope();
        var bus = scope.ServiceProvider.GetRequiredService<IMessageBus>();
        await bus.ScheduleAsync(message, delay);
    }
}
