using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.TypeSchema;

namespace Orchestraion.DelegateWorkflow.ValueObjects;

/// <summary>Input and output types of a workflow referenced by an execute-workflow node.</summary>
public sealed record SubWorkflowShape(Guid Id, string Name, string InputSchema, string OutputSchema);

/// <summary>
/// Validates and normalizes a delegate workflow graph. Cycles are allowed. Execute-workflow and output
/// nodes keep a spare unbound input port, and every connected input port inherits its feeder's type.
/// Checks that need sub-workflow types run only when <c>workflows</c> is supplied.
/// </summary>
public static class DelegateWorkflowGraphValidation
{
    public sealed record Result(
        IReadOnlyList<DelegateWorkflowNode> Nodes,
        IReadOnlyList<DelegateWorkflowConnection> Connections
    );

    public static Result Validate(
        string name,
        IReadOnlyList<DelegateWorkflowNode>? nodes,
        IReadOnlyList<DelegateWorkflowConnection>? connections = null,
        IReadOnlyDictionary<Guid, SubWorkflowShape>? workflows = null
    )
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new CommandValidationException("Delegate workflow name is required.");
        }

        nodes ??= [];
        connections ??= [];
        if (nodes.Count == 0)
        {
            nodes =
            [
                DelegateNodeDefaults.CreateWorkItemInputNode(),
                DelegateNodeDefaults.CreateOutputNode(),
            ];
        }

        var nodeIds = new HashSet<Guid>();
        var portIds = new HashSet<Guid>();
        var normalized = new List<DelegateWorkflowNode>(nodes.Count);
        foreach (var node in nodes)
        {
            if (!nodeIds.Add(node.Id))
            {
                throw new CommandValidationException($"Duplicate node id '{node.Id}'.");
            }

            normalized.Add(NormalizeNode(node, portIds, workflows));
        }

        if (normalized.Count(DelegateNodeDefaults.IsWorkItemInput) != 1)
        {
            throw new CommandValidationException(
                "Delegate workflow must include exactly one work-item-input node."
            );
        }

        if (normalized.Count(DelegateNodeDefaults.IsOutput) != 1)
        {
            throw new CommandValidationException(
                "Delegate workflow must include exactly one output node."
            );
        }

        var normalizedConnections = ValidateConnections(normalized, connections);
        normalized = InheritSchemas(normalized, normalizedConnections);
        normalized = EnsureSpareInputs(normalized, normalizedConnections, portIds);
        RejectAmbiguousCandidates(normalized, normalizedConnections);
        if (workflows is not null)
        {
            ValidateWorkItemPassThrough(normalized, normalizedConnections, workflows);
        }

        return new Result(normalized, normalizedConnections);
    }

    /// <summary>Union of the input port types connected on a node; what an output transformer receives as <c>input</c>.</summary>
    public static string ConnectedInputUnion(
        DelegateWorkflowNode node,
        IReadOnlyList<DelegateWorkflowConnection> connections
    )
    {
        var connected = node
            .Inputs.Where(p => connections.Any(c => c.InputPortId == p.Id))
            .Select(p => p.Schema)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return connected.Count switch
        {
            0 => DelegateNodeDefaults.UnknownSchema,
            1 => connected[0],
            _ => string.Join(" | ", connected.Select(s => $"({s})")),
        };
    }

    static DelegateWorkflowNode NormalizeNode(
        DelegateWorkflowNode node,
        HashSet<Guid> portIds,
        IReadOnlyDictionary<Guid, SubWorkflowShape>? workflows
    )
    {
        if (string.IsNullOrWhiteSpace(node.Name))
        {
            throw new CommandValidationException($"Node '{node.Id}' is missing a name.");
        }

        if (node.Position is null)
        {
            throw new CommandValidationException($"Node '{Describe(node)}' is missing a position.");
        }

        var style = node.Definition?.Style?.Trim().ToLowerInvariant();
        if (!DelegateNodeStyle.IsKnown(style))
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' has style '{node.Definition?.Style}'. Delegate workflows allow only '{DelegateNodeStyle.WorkItemInput}', '{DelegateNodeStyle.ExecuteWorkflow}', '{DelegateNodeStyle.Gate}', and '{DelegateNodeStyle.Output}'."
            );
        }

        var inputs = NormalizePorts(node, node.Inputs ?? [], portIds, "input");
        var outputs = NormalizePorts(node, node.Outputs ?? [], portIds, "output");
        JsonNode? spec;

        switch (style)
        {
            case DelegateNodeStyle.WorkItemInput:
            {
                if (inputs.Count > 0 || outputs.Count != 1)
                {
                    throw new CommandValidationException(
                        $"Node '{Describe(node)}' is a work-item-input and must have no inputs and exactly one output port."
                    );
                }

                var inputSchema = NormalizeInputSchema(node);
                spec = new JsonObject { [DelegateNodeDefaults.InputSchemaKey] = inputSchema };
                outputs =
                [
                    outputs[0] with
                    {
                        Schema = TypeScriptTypeSchema.Normalize(
                            DelegateNodeDefaults.WorkItemSchema(inputSchema)
                        ),
                    },
                ];
                break;
            }
            case DelegateNodeStyle.Output:
            {
                if (outputs.Count > 0)
                {
                    throw new CommandValidationException(
                        $"Node '{Describe(node)}' is an output and cannot have output ports."
                    );
                }

                if (node.Definition?.Spec is { } raw && raw.GetValueKind() != JsonValueKind.Null)
                {
                    throw new CommandValidationException(
                        $"Node '{Describe(node)}' output definition must not have a spec."
                    );
                }

                spec = null;
                break;
            }
            case DelegateNodeStyle.Gate:
            {
                if (outputs.Count != 1)
                {
                    throw new CommandValidationException(
                        $"Node '{Describe(node)}' is a gate and must have exactly one output port."
                    );
                }

                spec = NormalizeGateSpec(node);
                break;
            }
            default:
            {
                if (outputs.Count != 1)
                {
                    throw new CommandValidationException(
                        $"Node '{Describe(node)}' execute-workflow must have exactly one output port."
                    );
                }

                var executeSpec = NormalizeExecuteSpec(node, inputs);
                spec = executeSpec;
                var hasOutputTransformer = executeSpec.ContainsKey(DelegateNodeDefaults.OutputTransformerKey);
                var workflowId = Guid.Parse(executeSpec[DelegateNodeDefaults.WorkflowIdKey]!.GetValue<string>());
                if (workflows is not null)
                {
                    if (!workflows.TryGetValue(workflowId, out var shape))
                    {
                        throw new CommandValidationException(
                            $"Node '{Describe(node)}' references workflow {workflowId}, which does not exist."
                        );
                    }

                    if (!hasOutputTransformer)
                    {
                        outputs = [outputs[0] with { Schema = TypeScriptTypeSchema.Normalize(shape.OutputSchema) }];
                    }
                }

                break;
            }
        }

        return node with
        {
            Name = node.Name.Trim(),
            Inputs = inputs,
            Outputs = outputs,
            Definition = new DelegateNodeDefinition { Style = style, Spec = spec },
        };
    }

    static string NormalizeInputSchema(DelegateWorkflowNode node)
    {
        if (
            node.Definition?.Spec is not JsonObject spec
            || !spec.TryGetPropertyValue(DelegateNodeDefaults.InputSchemaKey, out var raw)
            || raw is null
        )
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' work-item-input definition requires 'inputSchema'."
            );
        }

        try
        {
            var typescript = TypeScriptTypeSchema.CoerceToTypeScript(raw);
            if (TypeSchemaCompatibility.ParseError(typescript) is { } error)
            {
                throw new CommandValidationException(error);
            }

            return typescript;
        }
        catch (Exception ex) when (ex is TypeSchemaException or JsonException or CommandValidationException)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' inputSchema is not a valid TypeScript type: {ex.Message}"
            );
        }
    }

    static JsonObject NormalizeExecuteSpec(
        DelegateWorkflowNode node,
        IReadOnlyList<DelegateWorkflowPort> inputs
    )
    {
        if (node.Definition?.Spec is not JsonObject spec)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' execute-workflow definition requires a spec with 'workflowId'."
            );
        }

        if (
            spec[DelegateNodeDefaults.WorkflowIdKey] is not JsonValue idValue
            || idValue.GetValueKind() != JsonValueKind.String
            || !Guid.TryParse(idValue.GetValue<string>(), out var workflowId)
        )
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' execute-workflow requires a GUID 'workflowId'."
            );
        }

        var normalized = new JsonObject { [DelegateNodeDefaults.WorkflowIdKey] = workflowId.ToString("D") };
        if (OptionalText(node, spec, DelegateNodeDefaults.DescriptionKey) is { } description)
        {
            normalized[DelegateNodeDefaults.DescriptionKey] = description.Trim();
        }

        if (spec[DelegateNodeDefaults.InputTransformersKey] is { } rawTransformers)
        {
            if (rawTransformers is not JsonObject transformers)
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' inputTransformers must map input port ids to JavaScript bodies."
                );
            }

            var known = inputs.Select(p => p.Id.ToString("D")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var kept = new JsonObject();
            foreach (var (portId, body) in transformers)
            {
                if (body is null || body.GetValueKind() == JsonValueKind.Null)
                {
                    continue;
                }

                if (body.GetValueKind() != JsonValueKind.String)
                {
                    throw new CommandValidationException(
                        $"Node '{Describe(node)}' input transformer for port '{portId}' must be a string."
                    );
                }

                var text = body.GetValue<string>();
                if (string.IsNullOrWhiteSpace(text) || !Guid.TryParse(portId, out var parsed) || !known.Contains(parsed.ToString("D")))
                {
                    continue;
                }

                kept[parsed.ToString("D")] = text;
            }

            if (kept.Count > 0)
            {
                normalized[DelegateNodeDefaults.InputTransformersKey] = kept;
            }
        }

        if (OptionalText(node, spec, DelegateNodeDefaults.OutputTransformerKey) is { } outputTransformer)
        {
            normalized[DelegateNodeDefaults.OutputTransformerKey] = outputTransformer;
        }

        return normalized;
    }

    static JsonObject NormalizeGateSpec(DelegateWorkflowNode node)
    {
        if (
            node.Definition?.Spec is not JsonObject spec
            || OptionalText(node, spec, DelegateNodeDefaults.GateBodyKey) is not { } body
        )
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' gate definition requires a JavaScript 'body'."
            );
        }

        var normalized = new JsonObject { [DelegateNodeDefaults.GateBodyKey] = body };
        if (OptionalText(node, spec, DelegateNodeDefaults.DescriptionKey) is { } description)
        {
            normalized[DelegateNodeDefaults.DescriptionKey] = description.Trim();
        }

        if (spec[DelegateNodeDefaults.GatePollIntervalKey] is { } poll && poll.GetValueKind() != JsonValueKind.Null)
        {
            if (
                poll.GetValueKind() != JsonValueKind.Number
                || !decimal.TryParse(poll.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds)
                || seconds != decimal.Truncate(seconds)
                || seconds is < 1 or > DelegateNodeDefaults.MaxGatePollIntervalSeconds
            )
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' '{DelegateNodeDefaults.GatePollIntervalKey}' must be a whole number of seconds from 1 to {DelegateNodeDefaults.MaxGatePollIntervalSeconds}."
                );
            }

            normalized[DelegateNodeDefaults.GatePollIntervalKey] = (int)seconds;
        }

        return normalized;
    }

    static string? OptionalText(DelegateWorkflowNode node, JsonObject spec, string key)
    {
        if (spec[key] is not { } raw || raw.GetValueKind() == JsonValueKind.Null)
        {
            return null;
        }

        if (raw.GetValueKind() != JsonValueKind.String)
        {
            throw new CommandValidationException($"Node '{Describe(node)}' '{key}' must be a string.");
        }

        var text = raw.GetValue<string>();
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    static List<DelegateWorkflowPort> NormalizePorts(
        DelegateWorkflowNode node,
        IReadOnlyList<DelegateWorkflowPort> ports,
        HashSet<Guid> portIds,
        string role
    )
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<DelegateWorkflowPort>(ports.Count);
        foreach (var port in ports)
        {
            if (string.IsNullOrWhiteSpace(port.Name))
            {
                throw new CommandValidationException($"Node '{Describe(node)}' has a port with an empty name.");
            }

            var portName = port.Name.Trim();
            if (!names.Add(portName))
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' has duplicate {role} port name '{portName}'."
                );
            }

            if (!portIds.Add(port.Id))
            {
                throw new CommandValidationException($"Duplicate port id '{port.Id}' in delegate workflow.");
            }

            if (TypeSchemaCompatibility.ParseError(port.Schema) is { } error)
            {
                throw new CommandValidationException($"Node '{Describe(node)}' port '{portName}' {error}.");
            }

            result.Add(port with { Name = portName, Schema = TypeScriptTypeSchema.Normalize(port.Schema) });
        }

        return result;
    }

    static List<DelegateWorkflowConnection> ValidateConnections(
        IReadOnlyList<DelegateWorkflowNode> nodes,
        IReadOnlyList<DelegateWorkflowConnection> connections
    )
    {
        var outputPorts = nodes.SelectMany(n => n.Outputs.Select(p => p.Id)).ToHashSet();
        var inputPorts = nodes.SelectMany(n => n.Inputs.Select(p => p.Id)).ToHashSet();
        var ids = new HashSet<Guid>();
        var usedInputs = new HashSet<Guid>();
        var result = new List<DelegateWorkflowConnection>(connections.Count);
        foreach (var connection in connections)
        {
            if (!ids.Add(connection.Id))
            {
                throw new CommandValidationException($"Duplicate connection id '{connection.Id}'.");
            }

            if (!outputPorts.Contains(connection.OutputPortId))
            {
                throw new CommandValidationException(
                    $"Connection '{connection.Id}' output port '{connection.OutputPortId}' is not an output of a node in this delegate workflow."
                );
            }

            if (!inputPorts.Contains(connection.InputPortId))
            {
                throw new CommandValidationException(
                    $"Connection '{connection.Id}' input port '{connection.InputPortId}' is not an input of a node in this delegate workflow."
                );
            }

            if (!usedInputs.Add(connection.InputPortId))
            {
                throw new CommandValidationException(
                    $"Input port '{connection.InputPortId}' is already connected; one input may only receive from one output."
                );
            }

            result.Add(connection);
        }

        return result;
    }

    /// <summary>
    /// Connected inputs take their feeder's type, and a gate's output is the union of its connected
    /// inputs. Gates feeding gates settle over a few passes; a gate cycle that never settles is unknown.
    /// </summary>
    static List<DelegateWorkflowNode> InheritSchemas(
        List<DelegateWorkflowNode> nodes,
        IReadOnlyList<DelegateWorkflowConnection> connections
    )
    {
        for (var pass = 0; pass <= nodes.Count; pass++)
        {
            nodes = InheritInputSchemas(nodes, connections);
            var changed = false;
            nodes = nodes
                .Select(node =>
                {
                    if (!DelegateNodeDefaults.IsGate(node))
                    {
                        return node;
                    }

                    var schema = TypeScriptTypeSchema.Normalize(ConnectedInputUnion(node, connections));
                    if (node.Outputs[0].Schema == schema)
                    {
                        return node;
                    }

                    changed = true;
                    return node with { Outputs = [node.Outputs[0] with { Schema = schema }] };
                })
                .ToList();
            if (!changed)
            {
                return nodes;
            }
        }

        nodes = nodes
            .Select(node =>
                DelegateNodeDefaults.IsGate(node)
                    ? node with { Outputs = [node.Outputs[0] with { Schema = DelegateNodeDefaults.UnknownSchema }] }
                    : node
            )
            .ToList();
        return InheritInputSchemas(nodes, connections);
    }

    static List<DelegateWorkflowNode> InheritInputSchemas(
        List<DelegateWorkflowNode> nodes,
        IReadOnlyList<DelegateWorkflowConnection> connections
    )
    {
        var outputSchemas = nodes.SelectMany(n => n.Outputs).ToDictionary(p => p.Id, p => p.Schema);
        var feeders = connections.ToDictionary(c => c.InputPortId, c => c.OutputPortId);
        return nodes
            .Select(node =>
                node with
                {
                    Inputs = node
                        .Inputs.Select(port =>
                            port with
                            {
                                Schema = feeders.TryGetValue(port.Id, out var feeder)
                                    ? outputSchemas[feeder]
                                    : DelegateNodeDefaults.UnknownSchema,
                            }
                        )
                        .ToList(),
                }
            )
            .ToList();
    }

    static List<DelegateWorkflowNode> EnsureSpareInputs(
        List<DelegateWorkflowNode> nodes,
        IReadOnlyList<DelegateWorkflowConnection> connections,
        HashSet<Guid> portIds
    )
    {
        var connected = connections.Select(c => c.InputPortId).ToHashSet();
        return nodes
            .Select(node =>
            {
                if (DelegateNodeDefaults.IsWorkItemInput(node) || node.Inputs.Any(p => !connected.Contains(p.Id)))
                {
                    return node;
                }

                var spareId = Guid.NewGuid();
                while (!portIds.Add(spareId))
                {
                    spareId = Guid.NewGuid();
                }

                var spare = new DelegateWorkflowPort
                {
                    Id = spareId,
                    Name = NextUniquePortName(DelegateNodeDefaults.InputPortBaseName, node.Inputs.Select(p => p.Name)),
                    Schema = DelegateNodeDefaults.UnknownSchema,
                };
                return node with { Inputs = [.. node.Inputs, spare] };
            })
            .ToList();
    }

    static void RejectAmbiguousCandidates(
        IReadOnlyList<DelegateWorkflowNode> nodes,
        IReadOnlyList<DelegateWorkflowConnection> connections
    )
    {
        var nodeByInput = nodes.SelectMany(n => n.Inputs.Select(p => (p.Id, Node: n))).ToDictionary(x => x.Id, x => x.Node);
        foreach (var node in nodes)
        {
            var outputs = node.Outputs.Select(p => p.Id).ToHashSet();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var connection in connections.Where(c => outputs.Contains(c.OutputPortId)))
            {
                var target = nodeByInput[connection.InputPortId];
                var key = DelegateNodeDefaults.CandidateKey(target);
                if (!seen.Add(key))
                {
                    throw new CommandValidationException(
                        $"Node '{Describe(node)}' has more than one outgoing connection to '{key}'; each next step must be a distinct workflow or gate so routing is unambiguous."
                    );
                }

                if (DelegateNodeDefaults.IsGate(node) && !names.Add(target.Name.Trim()))
                {
                    throw new CommandValidationException(
                        $"Gate '{Describe(node)}' connects to more than one node named '{target.Name.Trim()}'; rename one so the gate can navigate by name."
                    );
                }
            }
        }
    }

    static void ValidateWorkItemPassThrough(
        IReadOnlyList<DelegateWorkflowNode> nodes,
        IReadOnlyList<DelegateWorkflowConnection> connections,
        IReadOnlyDictionary<Guid, SubWorkflowShape> workflows
    )
    {
        var feeders = connections.ToDictionary(c => c.InputPortId);
        foreach (var node in nodes.Where(DelegateNodeDefaults.IsExecuteWorkflow))
        {
            var shape = workflows[DelegateNodeDefaults.ReadWorkflowId(node)!.Value];
            var expected = DelegateNodeDefaults.WorkItemSchema(shape.InputSchema);
            foreach (var port in node.Inputs.Where(p => feeders.ContainsKey(p.Id)))
            {
                if (DelegateNodeDefaults.ReadInputTransformer(node, port.Id) is not null)
                {
                    continue;
                }

                if (!TypeSchemaCompatibility.OutputSatisfiesInput(port.Schema, expected, out var reason))
                {
                    throw new CommandValidationException(
                        $"Node '{Describe(node)}' input '{port.Name}' has no input transformer, so its value must be the work item for workflow '{shape.Name}' ({expected}): {reason}."
                    );
                }
            }
        }
    }

    static string NextUniquePortName(string baseName, IEnumerable<string> existing)
    {
        var taken = new HashSet<string>(existing, StringComparer.Ordinal);
        if (!taken.Contains(baseName))
        {
            return baseName;
        }

        var n = 2;
        while (taken.Contains($"{baseName}{n}"))
        {
            n++;
        }

        return $"{baseName}{n}";
    }

    static string Describe(DelegateWorkflowNode node) =>
        string.IsNullOrWhiteSpace(node.Name) ? node.Id.ToString() : $"{node.Name.Trim()} ({node.Id})";
}
