using System.Text.Json.Nodes;
using Orchestraion.TypeSchema;
using Orchestraion.Workflows.Contracts;

namespace Orchestraion.Workflows.Execution;

public static class WorkflowGraphNavigation
{
    public static WorkflowNode RequireWorkItemInput(WorkflowSnapshot snapshot)
    {
        var inputs = snapshot.Nodes.Where(WorkItemInputDefaults.IsWorkItemInput).ToList();
        if (inputs.Count != 1)
        {
            throw new InvalidOperationException(
                $"Workflow snapshot {snapshot.Id} must have exactly one work-item-input node."
            );
        }

        return inputs[0];
    }

    public static string RequireInputSchema(WorkflowNode workItemInput)
    {
        if (
            workItemInput.Definition?.Spec is JsonObject spec
            && spec.TryGetPropertyValue("inputSchema", out var schema)
            && schema is not null
        )
        {
            return TypeScriptTypeSchema.CoerceToTypeScript(schema);
        }

        return WorkItemInputDefaults.DefaultInputSchema;
    }

    public static IReadOnlyDictionary<Guid, WorkflowPort> PortsById(WorkflowSnapshot snapshot)
    {
        var map = new Dictionary<Guid, WorkflowPort>();
        foreach (var node in snapshot.Nodes)
        {
            foreach (var port in node.Inputs)
            {
                map[port.Id] = port;
            }

            foreach (var port in node.Outputs)
            {
                map[port.Id] = port;
            }
        }

        return map;
    }

    public static IReadOnlyDictionary<Guid, WorkflowNode> NodesByPortId(WorkflowSnapshot snapshot)
    {
        var map = new Dictionary<Guid, WorkflowNode>();
        foreach (var node in snapshot.Nodes)
        {
            foreach (var port in node.Inputs)
            {
                map[port.Id] = node;
            }

            foreach (var port in node.Outputs)
            {
                map[port.Id] = node;
            }
        }

        return map;
    }

    /// <summary>
    /// Ready worker-scheduled nodes whose every inbound connection is satisfied,
    /// excluding nodes already issued for the current generation. Ordered by snapshot node order.
    /// </summary>
    public static IReadOnlyList<WorkflowNode> ReadyNodes(
        WorkflowSnapshot snapshot,
        IReadOnlySet<Guid> issuedNodeIds,
        IReadOnlyDictionary<Guid, JsonNode?> concludedOutputsByPortId
    )
    {
        var ready = new List<WorkflowNode>();

        foreach (var node in snapshot.Nodes)
        {
            if (
                !InlineNodeDefaults.IsWorkerScheduled(node)
                || issuedNodeIds.Contains(node.Id)
            )
            {
                continue;
            }

            if (InboundSatisfied(snapshot, node, concludedOutputsByPortId))
            {
                ready.Add(node);
            }
        }

        return ready;
    }

    /// <summary>
    /// Ready inline (gate/retry) nodes whose required inbound connections are satisfied.
    /// </summary>
    public static IReadOnlyList<WorkflowNode> ReadyInlineNodes(
        WorkflowSnapshot snapshot,
        IReadOnlyDictionary<Guid, JsonNode?> concludedOutputsByPortId,
        IReadOnlySet<Guid> alreadyConcludedInlineNodeIds
    )
    {
        var ready = new List<WorkflowNode>();

        foreach (var node in snapshot.Nodes)
        {
            if (!InlineNodeDefaults.IsInline(node) || alreadyConcludedInlineNodeIds.Contains(node.Id))
            {
                continue;
            }

            if (InlineNodeDefaults.IsRetry(node))
            {
                if (RetryInboundReady(snapshot, node, concludedOutputsByPortId))
                {
                    ready.Add(node);
                }

                continue;
            }

            // Gate: every *connected* input must be satisfied; spare unbound inputs are ignored.
            var connected = snapshot
                .Connections.Where(c => node.Inputs.Any(p => p.Id == c.InputPortId))
                .ToList();
            if (connected.Count == 0)
            {
                continue;
            }

            if (connected.All(c => concludedOutputsByPortId.ContainsKey(c.OutputPortId)))
            {
                ready.Add(node);
            }
        }

        return ready;
    }

    public static bool InboundSatisfied(
        WorkflowSnapshot snapshot,
        WorkflowNode node,
        IReadOnlyDictionary<Guid, JsonNode?> concludedOutputsByPortId
    )
    {
        var inbound = snapshot
            .Connections.Where(c => node.Inputs.Any(p => p.Id == c.InputPortId))
            .ToList();
        if (inbound.Count == 0)
        {
            return false;
        }

        return inbound.All(c => concludedOutputsByPortId.ContainsKey(c.OutputPortId));
    }

    /// <summary>
    /// Retry is ready when the primary <c>input</c> feeder has concluded, or when the
    /// <c>retry</c> feeder has concluded (rework path).
    /// </summary>
    public static bool RetryInboundReady(
        WorkflowSnapshot snapshot,
        WorkflowNode node,
        IReadOnlyDictionary<Guid, JsonNode?> concludedOutputsByPortId
    )
    {
        var inputPort = node.Inputs.FirstOrDefault(p =>
            p.Name == InlineNodeDefaults.RetryInputPortName
        );
        var retryPort = node.Inputs.FirstOrDefault(p =>
            p.Name == InlineNodeDefaults.RetryRetryPortName
        );
        if (inputPort is null || retryPort is null)
        {
            return false;
        }

        var inputFeeder = snapshot.Connections.FirstOrDefault(c => c.InputPortId == inputPort.Id);
        var retryFeeder = snapshot.Connections.FirstOrDefault(c => c.InputPortId == retryPort.Id);

        var inputReady =
            inputFeeder is not null
            && concludedOutputsByPortId.ContainsKey(inputFeeder.OutputPortId);
        var retryReady =
            retryFeeder is not null
            && concludedOutputsByPortId.ContainsKey(retryFeeder.OutputPortId);

        return inputReady || retryReady;
    }

    public static int ReadGeneration(JsonObject? metadata)
    {
        if (
            metadata is null
            || !metadata.TryGetPropertyValue(InlineNodeDefaults.MetadataGenerationKey, out var raw)
            || raw is null
            || raw.GetValueKind() != System.Text.Json.JsonValueKind.Number
        )
        {
            return 0;
        }

        return raw.GetValue<int>();
    }

    public static JsonObject BuildIssuedInputs(
        WorkflowNode node,
        WorkflowSnapshot snapshot,
        IReadOnlyDictionary<Guid, JsonNode?> concludedOutputsByPortId
    )
    {
        var nodesByPort = NodesByPortId(snapshot);
        var portsById = PortsById(snapshot);
        var inputs = new JsonObject();

        foreach (var connection in snapshot.Connections.Where(c =>
            node.Inputs.Any(p => p.Id == c.InputPortId)
        ))
        {
            var inputPort = portsById[connection.InputPortId];
            var sourceNode = nodesByPort[connection.OutputPortId];
            var sourcePort = portsById[connection.OutputPortId];
            concludedOutputsByPortId.TryGetValue(connection.OutputPortId, out var value);

            inputs[inputPort.Id.ToString("D")] = new JsonObject
            {
                ["portId"] = inputPort.Id.ToString("D"),
                ["portName"] = inputPort.Name,
                ["value"] = value?.DeepClone(),
                ["from"] = new JsonObject
                {
                    ["nodeId"] = sourceNode.Id.ToString("D"),
                    ["nodeName"] = sourceNode.Name,
                    ["outputPortId"] = sourcePort.Id.ToString("D"),
                    ["outputPortName"] = sourcePort.Name,
                },
            };
        }

        return inputs;
    }

    public static JsonObject BuildNodeWorkItemData(WorkflowNode node, JsonObject issuedInputs)
    {
        var definition = node.Definition ?? new NodeDefinition();
        var inputsByName = new JsonObject();
        foreach (var property in issuedInputs)
        {
            if (property.Value is not JsonObject entry)
            {
                continue;
            }

            var portName = entry["portName"]?.GetValue<string>() ?? property.Key;
            inputsByName[portName] = entry["value"]?.DeepClone();
        }

        var inputPorts = new JsonArray();
        foreach (var port in node.Inputs)
        {
            inputPorts.Add(
                new JsonObject
                {
                    ["id"] = port.Id.ToString("D"),
                    ["name"] = port.Name,
                    ["schema"] = port.Schema,
                }
            );
        }

        var outputPorts = new JsonArray();
        foreach (var port in node.Outputs)
        {
            outputPorts.Add(
                new JsonObject
                {
                    ["id"] = port.Id.ToString("D"),
                    ["name"] = port.Name,
                    ["schema"] = port.Schema,
                }
            );
        }

        return new JsonObject
        {
            ["node"] = new JsonObject
            {
                ["id"] = node.Id.ToString("D"),
                ["name"] = node.Name,
                ["style"] = definition.Style,
                ["spec"] = definition.Spec?.DeepClone(),
                ["inputs"] = inputPorts,
                ["outputs"] = outputPorts,
            },
            ["inputs"] = inputsByName,
        };
    }

    public static JsonObject RecordProducedOutputs(WorkflowNode node, JsonNode workItemData)
    {
        var outputs = new JsonObject();
        JsonNode? defaultValue = workItemData;
        if (
            workItemData is JsonObject dataObj
            && dataObj.TryGetPropertyValue("outputs", out var explicitOutputs)
            && explicitOutputs is JsonObject named
        )
        {
            foreach (var port in node.Outputs)
            {
                if (named.TryGetPropertyValue(port.Name, out var byName))
                {
                    outputs[port.Id.ToString("D")] = byName?.DeepClone();
                }
                else if (named.TryGetPropertyValue(port.Id.ToString("D"), out var byId))
                {
                    outputs[port.Id.ToString("D")] = byId?.DeepClone();
                }
                // Missing names are refused on the worker before Succeed; leave unset here.
            }

            return outputs;
        }

        // Bare succeed data that is already a complete port-name map (older runs / natural
        // `{ out: value }` returns) — extract per-port values instead of nesting the map.
        if (
            workItemData is JsonObject bareNamed
            && node.Outputs.Count > 0
            && node.Outputs.All(port =>
                bareNamed.ContainsKey(port.Name) || bareNamed.ContainsKey(port.Id.ToString("D"))
            )
        )
        {
            foreach (var port in node.Outputs)
            {
                if (bareNamed.TryGetPropertyValue(port.Name, out var byName))
                {
                    outputs[port.Id.ToString("D")] = byName?.DeepClone();
                }
                else if (bareNamed.TryGetPropertyValue(port.Id.ToString("D"), out var byId))
                {
                    outputs[port.Id.ToString("D")] = byId?.DeepClone();
                }
            }

            return outputs;
        }

        foreach (var port in node.Outputs)
        {
            outputs[port.Id.ToString("D")] = defaultValue?.DeepClone();
        }

        return outputs;
    }
}
