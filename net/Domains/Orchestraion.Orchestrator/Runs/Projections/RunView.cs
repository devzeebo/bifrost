using System.Text.Json.Nodes;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Runs.Events;
using Marten.Events.Aggregation;

namespace Orchestraion.Runs.Projections;

public class RunView : SingleStreamProjection<RunView.Model, Guid>
{
    public sealed record Model
    {
        public Guid Id { get; init; }
        public Guid WorkItemId { get; init; }
        public int Position { get; init; }
        public DateTimeOffset CreatedAt { get; init; }
        public RunOutcome? Outcome { get; init; }
        public string? OutcomeReason { get; init; }
        public required JsonNode Data { get; init; }
        public required JsonObject Metadata { get; init; }
    }

    public Model Create(RunCreated e) =>
        new()
        {
            Id = e.Id,
            WorkItemId = e.WorkItemId,
            Position = e.Position,
            CreatedAt = e.CreatedAt,
            Outcome = null,
            OutcomeReason = null,
            Data = e.Data.DeepClone()!,
            Metadata = (JsonObject)e.Metadata.DeepClone()!,
        };

    public Model Apply(RunSucceeded e, Model view) =>
        view with
        {
            Outcome = RunOutcome.Succeeded,
            OutcomeReason = e.Reason,
        };

    public Model Apply(RunFailed e, Model view) =>
        view with
        {
            Outcome = RunOutcome.Failed,
            OutcomeReason = e.Reason,
        };

    public Model Apply(RunAbandoned e, Model view) =>
        view with
        {
            Outcome = RunOutcome.Abandoned,
            OutcomeReason = e.Reason,
        };

    public Model Apply(RunDataReplaced e, Model view) =>
        view with
        {
            Data = e.Data.DeepClone()!,
        };

    public Model Apply(RunMetadataReplaced e, Model view) =>
        view with
        {
            Metadata = (JsonObject)e.Metadata.DeepClone()!,
        };
}
