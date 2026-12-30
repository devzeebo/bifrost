using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.Workflows.Contracts;

namespace Orchestraion.Workflows.Execution;

/// <summary>
/// Root-work-item metadata for inline gate/retry conclusions and retry generations.
/// </summary>
public sealed class InlineExecutionState
{
    public int Generation { get; private set; }
    public Dictionary<Guid, int> RetryAttempts { get; } = new();
    public Dictionary<Guid, JsonNode?> ConcludedPorts { get; } = new();
    public HashSet<Guid> WaitingGateIds { get; } = new();

    public static InlineExecutionState Read(JsonObject? metadata)
    {
        var state = new InlineExecutionState();
        if (
            metadata is null
            || !metadata.TryGetPropertyValue(InlineNodeDefaults.MetadataInlineStateKey, out var raw)
            || raw is not JsonObject obj
        )
        {
            return state;
        }

        if (
            obj.TryGetPropertyValue("generation", out var gen)
            && gen is not null
            && gen.GetValueKind() == JsonValueKind.Number
        )
        {
            state.Generation = gen.GetValue<int>();
        }

        if (
            obj.TryGetPropertyValue("retryAttempts", out var attempts)
            && attempts is JsonObject attemptObj
        )
        {
            foreach (var property in attemptObj)
            {
                if (
                    Guid.TryParse(property.Key, out var nodeId)
                    && property.Value is not null
                    && property.Value.GetValueKind() == JsonValueKind.Number
                )
                {
                    state.RetryAttempts[nodeId] = property.Value.GetValue<int>();
                }
            }
        }

        if (
            obj.TryGetPropertyValue("concludedPorts", out var concluded)
            && concluded is JsonObject concludedObj
        )
        {
            foreach (var property in concludedObj)
            {
                if (Guid.TryParse(property.Key, out var portId))
                {
                    state.ConcludedPorts[portId] = property.Value?.DeepClone();
                }
            }
        }

        if (
            obj.TryGetPropertyValue("waitingGateIds", out var waiting)
            && waiting is JsonArray waitingArr
        )
        {
            foreach (var item in waitingArr)
            {
                if (
                    item is not null
                    && item.GetValueKind() == JsonValueKind.String
                    && Guid.TryParse(item.GetValue<string>(), out var gateId)
                )
                {
                    state.WaitingGateIds.Add(gateId);
                }
            }
        }

        return state;
    }

    public JsonObject ToJson()
    {
        var attempts = new JsonObject();
        foreach (var (nodeId, count) in RetryAttempts)
        {
            attempts[nodeId.ToString("D")] = count;
        }

        var concluded = new JsonObject();
        foreach (var (portId, value) in ConcludedPorts)
        {
            concluded[portId.ToString("D")] = value?.DeepClone();
        }

        var waiting = new JsonArray();
        foreach (var gateId in WaitingGateIds)
        {
            waiting.Add(gateId.ToString("D"));
        }

        return new JsonObject
        {
            ["generation"] = Generation,
            ["retryAttempts"] = attempts,
            ["concludedPorts"] = concluded,
            ["waitingGateIds"] = waiting,
        };
    }

    public void BumpGeneration() => Generation++;

    public void ClearConcludedPorts(IEnumerable<Guid> portIds)
    {
        foreach (var portId in portIds)
        {
            ConcludedPorts.Remove(portId);
        }
    }

    public void SetConcluded(Guid portId, JsonNode? value) =>
        ConcludedPorts[portId] = value?.DeepClone();
}
