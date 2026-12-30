using System.Text.Json.Nodes;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Runs.Aggregate;
using Orchestraion.Runs.Events;
using Wolverine.Marten;

namespace Orchestraion.Runs.Commands;

public static class ReplaceRunMetadataHandler
{
    public static void Validate(ReplaceRunMetadataApi.Command command, Run run)
    {
        if (command.Metadata is null)
        {
            throw new CommandValidationException("Metadata is required.");
        }

        run.EnsureExpected(command.Expected);
    }

    [WolverinePost("/replace-run-metadata"), EmptyResponse]
    [AggregateHandler]
    public static RunMetadataReplaced Handle(ReplaceRunMetadataApi.Command command, Run run) =>
        new()
        {
            Metadata = (JsonObject)command.Metadata.DeepClone()!,
            Actor = command.Actor,
            Reason = command.Reason,
        };
}
