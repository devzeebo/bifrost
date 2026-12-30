using System.Text.Json.Nodes;
using Orchestraion.WorkItems.Events;

namespace Orchestraion.WorkItems.Aggregate;

public class WorkItem
{
    public Guid Id { get; set; }
    public required JsonNode Data { get; set; }
    public WorkItemStatus Status { get; set; }
    public JsonObject Metadata { get; set; } = new();
    public List<Edge> Relationships { get; set; } = [];
    public HashSet<string> AppliedRequestKeys { get; set; } = new(StringComparer.Ordinal);
    public bool IsDeleted { get; set; }

    public sealed record Edge
    {
        public required Guid RelationshipTypeId { get; init; }
        public required RelationshipDirection Direction { get; init; }
        public required Guid RelatedWorkItemId { get; init; }
    }

    public void Apply(WorkItemCreated e)
    {
        Id = e.Id;
        Data = e.Data.DeepClone()!;
        Status = e.Status;
        Metadata = e.Metadata is null
            ? new JsonObject()
            : (JsonObject)e.Metadata.DeepClone()!;
        IsDeleted = false;
    }

    public void Apply(WorkItemDataReplaced e)
    {
        Data = e.Data.DeepClone()!;
    }

    public void Apply(WorkItemStatusChanged e)
    {
        Status = e.Status;
        if (e.RequestKey is { Length: > 0 } key)
        {
            AppliedRequestKeys.Add(key);
        }
    }

    public bool HasAppliedRequestKey(string requestKey) =>
        AppliedRequestKeys.Contains(requestKey);

    public void Apply(WorkItemMetadataReplaced e)
    {
        Metadata = (JsonObject)e.Metadata.DeepClone()!;
    }

    public void EnsureExpected(JsonObject? expected)
    {
        if (expected is null || expected.Count == 0)
        {
            return;
        }

        var state = new JsonObject
        {
            ["status"] = Status.Value,
            ["data"] = Data.DeepClone(),
            ["metadata"] = Metadata.DeepClone(),
        };
        if (!state.MatchesPartial(expected))
        {
            var expectedStatus = expected["status"]?.GetValue<string>();
            throw new CommandValidationException(
                expectedStatus is null
                    ? "Work item no longer matches the expected state."
                    : $"Work item no longer matches the expected state (expected status '{expectedStatus}', actual '{Status.Value}')."
            );
        }
    }

    public void Apply(RelationshipAdded e)
    {
        var edge = new Edge
        {
            RelationshipTypeId = e.RelationshipTypeId,
            Direction = e.Direction,
            RelatedWorkItemId = e.RelatedWorkItemId,
        };
        if (!Relationships.Contains(edge))
        {
            Relationships.Add(edge);
        }
    }

    public void Apply(RelationshipRemoved e)
    {
        Relationships.RemoveAll(r =>
            r.RelationshipTypeId == e.RelationshipTypeId
            && r.Direction == e.Direction
            && r.RelatedWorkItemId == e.RelatedWorkItemId
        );
    }

    public void Apply(WorkItemDeleted _)
    {
        IsDeleted = true;
        Relationships.Clear();
    }

    public bool HasEdge(
        Guid relationshipTypeId,
        RelationshipDirection direction,
        Guid relatedWorkItemId
    ) =>
        Relationships.Any(r =>
            r.RelationshipTypeId == relationshipTypeId
            && r.Direction == direction
            && r.RelatedWorkItemId == relatedWorkItemId
        );
}
