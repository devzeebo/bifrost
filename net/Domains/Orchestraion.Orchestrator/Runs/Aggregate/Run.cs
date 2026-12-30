using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Runs.Events;

namespace Orchestraion.Runs.Aggregate;

public class Run
{
    public Guid Id { get; set; }
    public Guid WorkItemId { get; set; }
    public int Position { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public RunOutcome? Outcome { get; set; }
    public string? OutcomeReason { get; set; }
    public required JsonNode Data { get; set; }
    public JsonObject Metadata { get; set; } = new();

    public void Apply(RunCreated e)
    {
        Id = e.Id;
        WorkItemId = e.WorkItemId;
        Position = e.Position;
        CreatedAt = e.CreatedAt;
        Outcome = null;
        OutcomeReason = null;
        Data = e.Data.DeepClone()!;
        Metadata = (JsonObject)e.Metadata.DeepClone()!;
    }

    public void Apply(RunSucceeded e)
    {
        Outcome = RunOutcome.Succeeded;
        OutcomeReason = e.Reason;
    }

    public void Apply(RunFailed e)
    {
        Outcome = RunOutcome.Failed;
        OutcomeReason = e.Reason;
    }

    public void Apply(RunAbandoned e)
    {
        Outcome = RunOutcome.Abandoned;
        OutcomeReason = e.Reason;
    }

    public void Apply(RunDataReplaced e) => Data = e.Data.DeepClone()!;

    public void Apply(RunMetadataReplaced e) => Metadata = (JsonObject)e.Metadata.DeepClone()!;

    public void EnsureExpected(JsonObject? expected)
    {
        if (expected is null || expected.Count == 0)
        {
            return;
        }

        var state = new JsonObject
        {
            ["outcome"] =
                Outcome is null
                    ? null
                    : JsonValue.Create(
                        JsonNamingPolicy.CamelCase.ConvertName(Outcome.Value.ToString())
                    ),
            ["data"] = Data.DeepClone(),
            ["metadata"] = Metadata.DeepClone(),
        };
        if (!state.MatchesPartial(expected))
        {
            throw new CommandValidationException("Run no longer matches the expected state.");
        }
    }

    public void EnsureCanEnd(JsonObject? expected)
    {
        EnsureExpected(expected);
        if (Outcome is not null && expected is { Count: > 0 })
        {
            throw new CommandValidationException("Run already has an outcome.");
        }
    }
}
