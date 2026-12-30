using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.TypeSchema;
using Orchestraion.Workflows.Contracts;

namespace Orchestraion.Workflows.ValueObjects;

public static class WorkflowGraphValidation
{
    public sealed record Result(
        IReadOnlyList<WorkflowNode> Nodes,
        IReadOnlyList<WorkflowConnection> Connections
    );

    public static Result Validate(
        string name,
        IReadOnlyList<WorkflowNode>? nodes,
        IReadOnlyList<WorkflowConnection>? connections = null
    )
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new CommandValidationException("Workflow name is required.");
        }

        nodes ??= [];
        connections ??= [];
        if (nodes.Count == 0)
        {
            nodes = [WorkItemInputDefaults.CreateNode(), WorkflowOutputDefaults.CreateNode()];
        }

        var nodeIds = new HashSet<Guid>();
        var portIds = new HashSet<Guid>();
        var outputPorts = new Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)>();
        var inputPorts = new Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)>();
        var normalizedNodes = new List<WorkflowNode>(nodes.Count);
        var workItemInputCount = 0;
        var workflowOutputCount = 0;

        foreach (var node in nodes)
        {
            if (!nodeIds.Add(node.Id))
            {
                throw new CommandValidationException($"Duplicate node id '{node.Id}'.");
            }

            if (string.IsNullOrWhiteSpace(node.Name))
            {
                throw new CommandValidationException(
                    $"Node '{node.Id}' is missing a name."
                );
            }

            if (node.Position is null)
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' is missing a position."
                );
            }

            if (node.Definition is null)
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' is missing a definition."
                );
            }

            if (string.IsNullOrWhiteSpace(node.Definition.Style))
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' is missing a definition style."
                );
            }

            DefinitionStyle style;
            try
            {
                style = new DefinitionStyle(node.Definition.Style);
            }
            catch (ContractValidationException ex)
            {
                throw new CommandValidationException(ex.Message);
            }

            var normalizedSpec = NormalizeDefinitionSpec(node, style, node.Definition.Spec);

            IReadOnlyList<WorkflowPort> normalizedInputs;
            IReadOnlyList<WorkflowPort> normalizedOutputs;
            if (style.Value == DefinitionStyle.WorkItemInput)
            {
                workItemInputCount++;
                (normalizedInputs, normalizedOutputs) = NormalizeWorkItemInputPorts(
                    node,
                    outputPorts,
                    portIds
                );
            }
            else if (style.Value == DefinitionStyle.Output)
            {
                workflowOutputCount++;
                (normalizedInputs, normalizedOutputs) = NormalizeWorkflowOutputPorts(
                    node,
                    inputPorts,
                    portIds
                );
            }
            else if (style.Value == DefinitionStyle.Retry)
            {
                (normalizedInputs, normalizedOutputs) = NormalizeRetryPorts(
                    node,
                    inputPorts,
                    outputPorts,
                    portIds
                );
            }
            else
            {
                normalizedInputs = NormalizePorts(
                    node,
                    node.Inputs,
                    inputPorts,
                    portIds,
                    role: "input"
                );
                normalizedOutputs = NormalizePorts(
                    node,
                    node.Outputs,
                    outputPorts,
                    portIds,
                    role: "output"
                );
            }

            if (style.Value == DefinitionStyle.Gate && normalizedInputs.Count == 0)
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' gate must have at least one input port."
                );
            }

            if (style.Value == DefinitionStyle.Harness)
            {
                ValidateHarnessPorts(node, normalizedInputs, normalizedOutputs);
            }

            normalizedNodes.Add(
                node with
                {
                    Name = node.Name.Trim(),
                    Position = node.Position,
                    Definition = new NodeDefinition
                    {
                        Style = style.Value,
                        Spec = normalizedSpec,
                    },
                    Inputs = normalizedInputs,
                    Outputs = normalizedOutputs,
                }
            );
        }

        if (workItemInputCount == 0)
        {
            throw new CommandValidationException(
                "Workflow must include exactly one work-item-input node."
            );
        }

        if (workItemInputCount > 1)
        {
            throw new CommandValidationException(
                "Workflow must include exactly one work-item-input node."
            );
        }

        if (workflowOutputCount > 1)
        {
            throw new CommandValidationException(
                "Workflow may include at most one output node."
            );
        }

        normalizedNodes = InheritWorkflowOutputSchemas(
            normalizedNodes,
            connections,
            inputPorts,
            outputPorts
        );

        var retryNodeIds = normalizedNodes
            .Where(InlineNodeDefaults.IsRetry)
            .Select(n => n.Id)
            .ToHashSet();

        var normalizedConnections = ValidateConnections(
            connections,
            inputPorts,
            outputPorts,
            retryNodeIds
        );

        normalizedNodes = EnsureGateSpareInputs(
            normalizedNodes,
            normalizedConnections,
            inputPorts,
            portIds
        );

        return new Result(normalizedNodes, normalizedConnections);
    }

    public const string OrchestraionNodeImage = "orchestraion/node";
    public const string OrchestraionNodeGhImage = "orchestraion/node-gh";

    static (IReadOnlyList<WorkflowPort> Inputs, IReadOnlyList<WorkflowPort> Outputs) NormalizeWorkItemInputPorts(
        WorkflowNode node,
        Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)> outputPorts,
        HashSet<Guid> portIds
    )
    {
        if (node.Inputs is { Count: > 0 })
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' is a work-item-input and cannot have input ports."
            );
        }

        if (node.Outputs is not { Count: 1 })
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' is a work-item-input and must have exactly one output port."
            );
        }

        var port = node.Outputs[0];
        if (string.IsNullOrWhiteSpace(port.Name))
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' has a port with an empty name."
            );
        }

        if (!portIds.Add(port.Id))
        {
            throw new CommandValidationException($"Duplicate port id '{port.Id}' in workflow.");
        }

        string normalizedOutputSchema;
        try
        {
            normalizedOutputSchema = TypeScriptTypeSchema.Normalize(port.Schema);
        }
        catch (Exception ex) when (ex is TypeSchemaException or JsonException)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' work-item-input output schema is fixed and cannot be changed."
            );
        }

        if (normalizedOutputSchema != WorkItemInputDefaults.OutputSchema)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' work-item-input output schema is fixed and cannot be changed."
            );
        }

        var cloned = port with
        {
            Name = port.Name.Trim(),
            Schema = WorkItemInputDefaults.OutputSchema,
        };
        outputPorts[cloned.Id] = (node, cloned);
        return ([], [cloned]);
    }

    static (IReadOnlyList<WorkflowPort> Inputs, IReadOnlyList<WorkflowPort> Outputs) NormalizeWorkflowOutputPorts(
        WorkflowNode node,
        Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)> inputPorts,
        HashSet<Guid> portIds
    )
    {
        if (node.Outputs is { Count: > 0 })
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' is an output and cannot have output ports."
            );
        }

        if (node.Inputs is not { Count: 1 })
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' is an output and must have exactly one input port."
            );
        }

        var port = node.Inputs[0];
        if (string.IsNullOrWhiteSpace(port.Name))
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' has a port with an empty name."
            );
        }

        if (!portIds.Add(port.Id))
        {
            throw new CommandValidationException($"Duplicate port id '{port.Id}' in workflow.");
        }

        var cloned = port with
        {
            Name = port.Name.Trim(),
            Schema = WorkflowOutputDefaults.DefaultSchema,
        };
        inputPorts[cloned.Id] = (node, cloned);
        return ([cloned], []);
    }

    static List<WorkflowNode> InheritWorkflowOutputSchemas(
        List<WorkflowNode> nodes,
        IReadOnlyList<WorkflowConnection> connections,
        Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)> inputPorts,
        Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)> outputPorts
    )
    {
        var result = new List<WorkflowNode>(nodes.Count);
        foreach (var node in nodes)
        {
            if (!WorkflowOutputDefaults.IsWorkflowOutput(node))
            {
                result.Add(node);
                continue;
            }

            var inputs = node.Inputs
                .Select(port =>
                {
                    var feeder = connections.FirstOrDefault(c => c.InputPortId == port.Id);
                    var schema =
                        feeder is not null && outputPorts.TryGetValue(feeder.OutputPortId, out var upstream)
                            ? upstream.Port.Schema
                            : WorkflowOutputDefaults.DefaultSchema;
                    return port with { Schema = schema };
                })
                .ToList();
            var updated = node with { Inputs = inputs };
            foreach (var port in inputs)
            {
                inputPorts[port.Id] = (updated, port);
            }

            result.Add(updated);
        }

        return result;
    }

    static JsonNode? NormalizeDefinitionSpec(
        WorkflowNode node,
        DefinitionStyle style,
        JsonNode? spec
    )
    {
        if (style.Value == DefinitionStyle.WorkItemInput)
        {
            return NormalizeWorkItemInputSpec(node, spec);
        }

        if (style.Value == DefinitionStyle.Output)
        {
            if (spec is not null && spec.GetValueKind() != JsonValueKind.Null)
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' output definition must not have a spec."
                );
            }

            return null;
        }

        if (style.Value == DefinitionStyle.Harness)
        {
            return NormalizeHarnessSkills(node, spec?.DeepClone());
        }

        if (style.Value == DefinitionStyle.Gate)
        {
            return NormalizeGateSpec(node, spec);
        }

        if (style.Value == DefinitionStyle.Retry)
        {
            return NormalizeRetrySpec(node, spec);
        }

        if (style.Value != DefinitionStyle.Script)
        {
            return spec?.DeepClone();
        }

        if (spec is not JsonObject scriptSpec)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' script definition requires a spec object with 'image' and 'body'."
            );
        }

        if (
            !scriptSpec.TryGetPropertyValue("body", out var bodyNode)
            || bodyNode is null
            || bodyNode.GetValueKind() != JsonValueKind.String
        )
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' script definition requires a string 'body'."
            );
        }

        var body = bodyNode.GetValue<string>();
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' script definition requires a non-empty 'body'."
            );
        }

        if (
            !scriptSpec.TryGetPropertyValue("image", out var imageNode)
            || imageNode is null
            || imageNode.GetValueKind() != JsonValueKind.String
        )
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' script definition requires a string 'image'."
            );
        }

        var image = imageNode.GetValue<string>().Trim();
        if (image != OrchestraionNodeImage && image != OrchestraionNodeGhImage)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' script image '{image}' is not supported. Expected '{OrchestraionNodeImage}' or '{OrchestraionNodeGhImage}'."
            );
        }

        var normalized = scriptSpec.DeepClone()!.AsObject();
        normalized["image"] = image;
        normalized["body"] = body;
        // Only harness nodes use skills; drop any carried over from older drafts.
        normalized.Remove("skills");
        return normalized;
    }

    static JsonNode NormalizeGateSpec(WorkflowNode node, JsonNode? spec)
    {
        if (spec is not JsonObject gateSpec)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' gate definition requires a spec object with 'body'."
            );
        }

        if (
            !gateSpec.TryGetPropertyValue("body", out var bodyNode)
            || bodyNode is null
            || bodyNode.GetValueKind() != JsonValueKind.String
        )
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' gate definition requires a string 'body'."
            );
        }

        var body = bodyNode.GetValue<string>();
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' gate definition requires a non-empty 'body'."
            );
        }

        return new JsonObject { ["body"] = body };
    }

    static JsonNode NormalizeRetrySpec(WorkflowNode node, JsonNode? spec)
    {
        if (spec is not JsonObject retrySpec)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' retry definition requires a spec object with '{InlineNodeDefaults.MaxRetriesKey}'."
            );
        }

        if (
            !retrySpec.TryGetPropertyValue(InlineNodeDefaults.MaxRetriesKey, out var maxNode)
            || maxNode is null
            || maxNode.GetValueKind() != JsonValueKind.Number
        )
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' retry definition requires a positive integer '{InlineNodeDefaults.MaxRetriesKey}'."
            );
        }

        int maxRetries;
        try
        {
            maxRetries = maxNode.GetValue<int>();
        }
        catch (InvalidOperationException)
        {
            maxRetries = checked((int)maxNode.GetValue<long>());
        }

        if (maxRetries < 1)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' retry '{InlineNodeDefaults.MaxRetriesKey}' must be at least 1."
            );
        }

        return new JsonObject { [InlineNodeDefaults.MaxRetriesKey] = maxRetries };
    }

    static void ValidateHarnessPorts(
        WorkflowNode node,
        IReadOnlyList<WorkflowPort> inputs,
        IReadOnlyList<WorkflowPort> outputs
    )
    {
        foreach (var port in inputs)
        {
            if (!TypeDocumentation.IsFullyDocumented(port.Schema))
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' harness input port '{port.Name}' requires JSDoc on the type (or on every object property)."
                );
            }
        }

        foreach (var port in outputs)
        {
            if (!TypeDocumentation.IsFullyDocumented(port.Schema))
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' harness output port '{port.Name}' requires JSDoc on the type (or on every object property)."
                );
            }

            if (!TypeSchemaStrictness.IsStrictCompatible(port.Schema))
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' harness output port '{port.Name}' must be a strict concrete type (no unknown, object, or open Record)."
                );
            }
        }
    }

    static JsonNode? NormalizeHarnessSkills(WorkflowNode node, JsonNode? spec)
    {
        if (spec is null)
        {
            return null;
        }

        if (spec is not JsonObject specObject)
        {
            return spec;
        }

        if (
            specObject.TryGetPropertyValue("toolProfile", out var toolProfileNode)
            && toolProfileNode is not null
            && toolProfileNode.GetValueKind() != JsonValueKind.Null
        )
        {
            if (
                toolProfileNode.GetValueKind() != JsonValueKind.String
                || toolProfileNode.GetValue<string>() is not { } profile
                || (
                    profile != "plan"
                    && profile != "implement"
                    && profile != "review"
                )
            )
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' toolProfile must be \"plan\", \"implement\", or \"review\" when present."
                );
            }

            specObject["toolProfile"] = profile;
        }

        if (
            !specObject.TryGetPropertyValue("skills", out var skillsNode)
            || skillsNode is null
        )
        {
            return specObject;
        }

        if (skillsNode is not JsonArray skills)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' skills must be an array of {{ capabilityId, skillVersionId? }}."
            );
        }

        var normalizedSkills = new JsonArray();
        for (var i = 0; i < skills.Count; i++)
        {
            if (skills[i] is not JsonObject skill)
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' skills[{i}] must be an object with capabilityId."
                );
            }

            if (
                !skill.TryGetPropertyValue("capabilityId", out var capabilityNode)
                || capabilityNode is null
                || capabilityNode.GetValueKind() != JsonValueKind.String
                || !Guid.TryParse(capabilityNode.GetValue<string>(), out var capabilityId)
            )
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' skills[{i}] requires a GUID capabilityId."
                );
            }

            var entry = new JsonObject { ["capabilityId"] = capabilityId.ToString("D") };
            if (
                skill.TryGetPropertyValue("skillVersionId", out var versionNode)
                && versionNode is not null
                && versionNode.GetValueKind() != JsonValueKind.Null
            )
            {
                if (
                    versionNode.GetValueKind() != JsonValueKind.String
                    || !Guid.TryParse(versionNode.GetValue<string>(), out var versionId)
                )
                {
                    throw new CommandValidationException(
                        $"Node '{Describe(node)}' skills[{i}] skillVersionId must be a GUID when present."
                    );
                }

                entry["skillVersionId"] = versionId.ToString("D");
            }

            normalizedSkills.Add(entry);
        }

        var result = specObject.DeepClone()!.AsObject();
        result["skills"] = normalizedSkills;
        return result;
    }

    static JsonNode NormalizeWorkItemInputSpec(WorkflowNode node, JsonNode? spec)
    {
        if (spec is not JsonObject specObject)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' work-item-input definition requires a spec object with 'inputSchema'."
            );
        }

        if (
            !specObject.TryGetPropertyValue("inputSchema", out var inputSchema)
            || inputSchema is null
        )
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' work-item-input definition requires 'inputSchema'."
            );
        }

        string typescript;
        try
        {
            typescript = TypeScriptTypeSchema.CoerceToTypeScript(inputSchema);
            _ = PortSchemaCompatibility.ParseWithoutRegistering(
                TypeScriptTypeSchema.ToJsonSchema(typescript)
            );
        }
        catch (Exception ex) when (ex is TypeSchemaException or JsonException or CommandValidationException)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' inputSchema is not a valid TypeScript type: {ex.Message}"
            );
        }
        catch (Exception ex)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' inputSchema is not a valid TypeScript type: {ex.Message}"
            );
        }

        var normalized = new JsonObject { ["inputSchema"] = typescript };
        return normalized;
    }

    static IReadOnlyList<WorkflowPort> NormalizePorts(
        WorkflowNode node,
        IReadOnlyList<WorkflowPort> ports,
        Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)> byRole,
        HashSet<Guid> portIds,
        string role
    )
    {
        var normalized = new List<WorkflowPort>(ports.Count);
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var port in ports)
        {
            if (string.IsNullOrWhiteSpace(port.Name))
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' has a port with an empty name."
                );
            }

            var name = port.Name.Trim();
            if (!names.Add(name))
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' has duplicate {role} port name '{name}'."
                );
            }

            if (!portIds.Add(port.Id))
            {
                throw new CommandValidationException(
                    $"Duplicate port id '{port.Id}' in workflow."
                );
            }

            PortSchemaCompatibility.EnsureParseable(port.Schema, node, port);

            string typescript;
            try
            {
                typescript = TypeScriptTypeSchema.Normalize(port.Schema);
            }
            catch (Exception ex) when (ex is TypeSchemaException or JsonException)
            {
                throw new CommandValidationException(
                    $"Node '{Describe(node)}' port '{name}' has an invalid TypeScript type '{port.Schema}': {ex.Message}"
                );
            }

            var cloned = port with { Name = name, Schema = typescript };
            byRole[cloned.Id] = (node, cloned);
            normalized.Add(cloned);
        }

        return normalized;
    }

    static (
        IReadOnlyList<WorkflowPort> Inputs,
        IReadOnlyList<WorkflowPort> Outputs
    ) NormalizeRetryPorts(
        WorkflowNode node,
        Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)> inputPorts,
        Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)> outputPorts,
        HashSet<Guid> portIds
    )
    {
        var inputs = NormalizePorts(node, node.Inputs, inputPorts, portIds, role: "input");
        var outputs = NormalizePorts(node, node.Outputs, outputPorts, portIds, role: "output");

        if (inputs.Count != 2)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' retry must have exactly two input ports named '{InlineNodeDefaults.RetryInputPortName}' and '{InlineNodeDefaults.RetryRetryPortName}'."
            );
        }

        var names = inputs.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        if (
            !names.Contains(InlineNodeDefaults.RetryInputPortName)
            || !names.Contains(InlineNodeDefaults.RetryRetryPortName)
        )
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' retry input ports must be named '{InlineNodeDefaults.RetryInputPortName}' and '{InlineNodeDefaults.RetryRetryPortName}'."
            );
        }

        if (outputs.Count != 1)
        {
            throw new CommandValidationException(
                $"Node '{Describe(node)}' retry must have exactly one output port."
            );
        }

        // Display order: retry first, then the initial input feeder.
        var orderedInputs = new[]
        {
            inputs.Single(p => p.Name == InlineNodeDefaults.RetryRetryPortName),
            inputs.Single(p => p.Name == InlineNodeDefaults.RetryInputPortName),
        };

        return (orderedInputs, outputs);
    }

    static List<WorkflowNode> EnsureGateSpareInputs(
        List<WorkflowNode> nodes,
        IReadOnlyList<WorkflowConnection> connections,
        Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)> inputPorts,
        HashSet<Guid> portIds
    )
    {
        var connectedInputs = connections.Select(c => c.InputPortId).ToHashSet();
        var result = new List<WorkflowNode>(nodes.Count);

        foreach (var node in nodes)
        {
            if (!InlineNodeDefaults.IsGate(node))
            {
                result.Add(node);
                continue;
            }

            var hasSpare = node.Inputs.Any(port => !connectedInputs.Contains(port.Id));
            if (hasSpare)
            {
                result.Add(node);
                continue;
            }

            var spareId = Guid.NewGuid();
            while (!portIds.Add(spareId))
            {
                spareId = Guid.NewGuid();
            }

            var spareName = NextUniquePortName("in", node.Inputs.Select(p => p.Name));
            var spare = new WorkflowPort
            {
                Id = spareId,
                Name = spareName,
                Schema = "unknown",
            };
            inputPorts[spare.Id] = (node, spare);
            result.Add(node with { Inputs = [.. node.Inputs, spare] });
        }

        return result;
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

    static IReadOnlyList<WorkflowConnection> ValidateConnections(
        IReadOnlyList<WorkflowConnection> connections,
        Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)> inputPorts,
        Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)> outputPorts,
        IReadOnlySet<Guid> retryNodeIds
    )
    {
        var connectionIds = new HashSet<Guid>();
        var usedInputs = new HashSet<Guid>();
        var edges = new HashSet<(Guid OutputPortId, Guid InputPortId)>();
        var adjacency = new Dictionary<Guid, List<Guid>>();
        var normalized = new List<WorkflowConnection>(connections.Count);

        foreach (var connection in connections)
        {
            if (!connectionIds.Add(connection.Id))
            {
                throw new CommandValidationException(
                    $"Duplicate connection id '{connection.Id}'."
                );
            }

            if (!outputPorts.TryGetValue(connection.OutputPortId, out var output))
            {
                throw new CommandValidationException(
                    DescribeMissingOrWrongKind(
                        connection.Id,
                        connection.OutputPortId,
                        expectedKind: "output",
                        otherRolePorts: inputPorts,
                        otherKind: "input"
                    )
                );
            }

            if (!inputPorts.TryGetValue(connection.InputPortId, out var input))
            {
                throw new CommandValidationException(
                    DescribeMissingOrWrongKind(
                        connection.Id,
                        connection.InputPortId,
                        expectedKind: "input",
                        otherRolePorts: outputPorts,
                        otherKind: "output"
                    )
                );
            }

            if (!usedInputs.Add(connection.InputPortId))
            {
                throw new CommandValidationException(
                    $"Input port '{connection.InputPortId}' ('{input.Port.Name}') is already connected; one input may only receive from one output."
                );
            }

            if (!edges.Add((connection.OutputPortId, connection.InputPortId)))
            {
                throw new CommandValidationException(
                    $"Duplicate connection from output '{connection.OutputPortId}' to input '{connection.InputPortId}'."
                );
            }

            if (
                !PortSchemaCompatibility.OutputSatisfiesInput(
                    output.Port.Schema,
                    input.Port.Schema,
                    out var reason
                )
            )
            {
                throw new CommandValidationException(
                    $"Connection '{connection.Id}' from output '{output.Port.Name}' ({connection.OutputPortId}) to input '{input.Port.Name}' ({connection.InputPortId}) is rejected: {reason}."
                );
            }

            if (!adjacency.TryGetValue(output.Node.Id, out var targets))
            {
                targets = [];
                adjacency[output.Node.Id] = targets;
            }

            targets.Add(input.Node.Id);
            normalized.Add(connection);
        }

        RejectCyclesUnlessThroughRetry(adjacency, retryNodeIds);
        return normalized;
    }

    static string Describe(WorkflowNode node) =>
        string.IsNullOrWhiteSpace(node.Name) ? node.Id.ToString() : $"{node.Name.Trim()} ({node.Id})";

    static string DescribeMissingOrWrongKind(
        Guid connectionId,
        Guid portId,
        string expectedKind,
        Dictionary<Guid, (WorkflowNode Node, WorkflowPort Port)> otherRolePorts,
        string otherKind
    )
    {
        if (otherRolePorts.TryGetValue(portId, out var wrongKind))
        {
            return $"Connection '{connectionId}' {expectedKind} port '{portId}' ('{wrongKind.Port.Name}') exists as an {otherKind} on node '{wrongKind.Node.Id}', not an {expectedKind}.";
        }

        return $"Connection '{connectionId}' {expectedKind} port '{portId}' is not an {expectedKind} of a node in this workflow.";
    }

    static void RejectCyclesUnlessThroughRetry(
        Dictionary<Guid, List<Guid>> adjacency,
        IReadOnlySet<Guid> retryNodeIds
    )
    {
        var visiting = new HashSet<Guid>();
        var visited = new HashSet<Guid>();
        var stack = new List<Guid>();

        foreach (var nodeId in adjacency.Keys)
        {
            if (
                TryFindIllegalCycle(
                    nodeId,
                    adjacency,
                    retryNodeIds,
                    visiting,
                    visited,
                    stack,
                    out var cycle
                )
            )
            {
                var chain = string.Join(" -> ", cycle.Select(id => $"'{id}'"));
                throw new CommandValidationException(
                    $"Workflow connections form a cycle involving nodes {chain}; cycles are rejected at save unless they pass through a retry node."
                );
            }
        }
    }

    static bool TryFindIllegalCycle(
        Guid nodeId,
        Dictionary<Guid, List<Guid>> adjacency,
        IReadOnlySet<Guid> retryNodeIds,
        HashSet<Guid> visiting,
        HashSet<Guid> visited,
        List<Guid> stack,
        out List<Guid> cycle
    )
    {
        cycle = [];

        if (visited.Contains(nodeId))
        {
            return false;
        }

        if (visiting.Contains(nodeId))
        {
            var start = stack.IndexOf(nodeId);
            cycle = [.. stack.Skip(start), nodeId];
            return !cycle.Any(retryNodeIds.Contains);
        }

        visiting.Add(nodeId);
        stack.Add(nodeId);

        if (adjacency.TryGetValue(nodeId, out var targets))
        {
            foreach (var target in targets)
            {
                if (
                    TryFindIllegalCycle(
                        target,
                        adjacency,
                        retryNodeIds,
                        visiting,
                        visited,
                        stack,
                        out cycle
                    )
                )
                {
                    return true;
                }
            }
        }

        stack.RemoveAt(stack.Count - 1);
        visiting.Remove(nodeId);
        visited.Add(nodeId);
        return false;
    }
}
