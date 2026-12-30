using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Runs.Aggregate;
using Orchestraion.Runs.Events;
using Wolverine.Marten;

namespace Orchestraion.Runs.Commands;

public static class ReplaceRunDataHandler
{
    public static void Validate(ReplaceRunDataApi.Command command, Run run)
    {
        if (command.Data is null)
        {
            throw new CommandValidationException("Data is required.");
        }

        run.EnsureExpected(command.Expected);
    }

    [WolverinePost("/replace-run-data"), EmptyResponse]
    [AggregateHandler]
    public static RunDataReplaced Handle(ReplaceRunDataApi.Command command, Run run) =>
        new()
        {
            Data = command.Data,
            Actor = command.Actor,
            Reason = command.Reason,
        };
}
