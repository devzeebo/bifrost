using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.DelegateWorkflow.ValueObjects;
using Orchestraion.Workflows.Git;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Serialization;

namespace Orchestraion.DelegateWorkflow.Content;

/// <summary>
/// Maps a delegate workflow directory in a git repository to and from the in-memory graph.
/// <code>
/// delegate-workflow.yaml                 name, nodes (ports, position, style, spec file), connections
/// nodes/&lt;nodeId&gt;/spec.yaml               workflowId, description, inputTransformerFiles, outputTransformerFile
/// nodes/&lt;nodeId&gt;/inputs/&lt;portId&gt;.mjs     per-port input transformer
/// nodes/&lt;nodeId&gt;/output-transformer.mjs  node output transformer
/// nodes/&lt;nodeId&gt;/body.mjs                gate script
/// </code>
/// </summary>
public static class DelegateWorkflowDirectoryCodec
{
    public const string DelegateWorkflowFile = "delegate-workflow.yaml";
    public const string InputTransformerFilesKey = "inputTransformerFiles";
    public const string OutputTransformerFileKey = "outputTransformerFile";
    public const string GateBodyFileKey = "bodyFile";
    const string OutputTransformerFile = "output-transformer.mjs";
    const string GateBodyFile = "body.mjs";

    public sealed record Content(
        string Name,
        IReadOnlyList<DelegateWorkflowNode> Nodes,
        IReadOnlyList<DelegateWorkflowConnection> Connections
    );

    public static Content Read(IReadOnlyList<GitFile> files)
    {
        var byPath = files.ToDictionary(f => f.Path, StringComparer.Ordinal);
        if (!byPath.TryGetValue(DelegateWorkflowFile, out var rootFile))
        {
            throw new CommandValidationException(
                $"Delegate workflow directory is missing {DelegateWorkflowFile}."
            );
        }

        var root = ParseMapping(rootFile.ReadText(), DelegateWorkflowFile);
        var name = ReadString(root, "name", DelegateWorkflowFile) ?? string.Empty;
        var nodes = ReadSequence(root, "nodes").Select(n => ReadNode(n, byPath)).ToList();
        var connections = ReadSequence(root, "connections")
            .Select(raw =>
            {
                var connection = AsMapping(raw, "connection");
                return new DelegateWorkflowConnection
                {
                    Id = ReadGuid(connection, "id", "connection"),
                    OutputPortId = ReadGuid(connection, "output", "connection"),
                    InputPortId = ReadGuid(connection, "input", "connection"),
                };
            })
            .ToList();

        var graph = DelegateWorkflowGraphValidation.Validate(name, nodes, connections);
        return new Content(name.Trim(), graph.Nodes, graph.Connections);
    }

    public static IReadOnlyList<GitFile> Write(
        string name,
        IReadOnlyList<DelegateWorkflowNode> nodes,
        IReadOnlyList<DelegateWorkflowConnection> connections
    )
    {
        var files = new List<GitFile>();
        var nodeEntries = new List<object?>();

        foreach (var node in nodes)
        {
            var entry = new Dictionary<string, object?>
            {
                ["id"] = node.Id.ToString(),
                ["name"] = node.Name,
                ["position"] = new Dictionary<string, object?>
                {
                    ["x"] = node.Position.X,
                    ["y"] = node.Position.Y,
                },
                ["inputs"] = node.Inputs.Select(PortToYaml).ToList(),
                ["outputs"] = node.Outputs.Select(PortToYaml).ToList(),
                ["style"] = node.Definition?.Style,
            };

            if (node.Definition?.Spec is JsonObject spec)
            {
                var directory = $"nodes/{node.Id}";
                var specFile = $"{directory}/spec.yaml";
                entry["spec"] = specFile;
                files.Add(WriteSpec(directory, specFile, spec, files));
            }

            nodeEntries.Add(entry);
        }

        var document = new Dictionary<string, object?>
        {
            ["name"] = name,
            ["nodes"] = nodeEntries,
            ["connections"] = connections
                .Select(connection =>
                    (object?)
                        new Dictionary<string, object?>
                        {
                            ["id"] = connection.Id.ToString(),
                            ["output"] = connection.OutputPortId.ToString(),
                            ["input"] = connection.InputPortId.ToString(),
                        }
                )
                .ToList(),
        };

        files.Insert(0, GitFile.Text(DelegateWorkflowFile, Serializer.Serialize(document)));
        return files;
    }

    static GitFile WriteSpec(string directory, string specFile, JsonObject spec, List<GitFile> files)
    {
        var value = new JsonObject();
        foreach (var (key, property) in spec)
        {
            if (key == DelegateNodeDefaults.InputTransformersKey && property is JsonObject transformers)
            {
                var references = new JsonObject();
                foreach (var (portId, body) in transformers)
                {
                    if (body is JsonValue bodyValue && bodyValue.TryGetValue<string>(out var text))
                    {
                        var relative = $"inputs/{portId}.mjs";
                        references[portId] = relative;
                        files.Add(GitFile.Text($"{directory}/{relative}", text));
                    }
                }

                if (references.Count > 0)
                {
                    value[InputTransformerFilesKey] = references;
                }

                continue;
            }

            if (
                key == DelegateNodeDefaults.OutputTransformerKey
                && property is JsonValue outputValue
                && outputValue.TryGetValue<string>(out var outputText)
            )
            {
                value[OutputTransformerFileKey] = OutputTransformerFile;
                files.Add(GitFile.Text($"{directory}/{OutputTransformerFile}", outputText));
                continue;
            }

            if (
                key == DelegateNodeDefaults.GateBodyKey
                && property is JsonValue gateValue
                && gateValue.TryGetValue<string>(out var gateText)
            )
            {
                value[GateBodyFileKey] = GateBodyFile;
                files.Add(GitFile.Text($"{directory}/{GateBodyFile}", gateText));
                continue;
            }

            value[key] = property?.DeepClone();
        }

        return GitFile.Text(specFile, Serializer.Serialize(JsonToYaml(value)));
    }

    static DelegateWorkflowNode ReadNode(YamlNode yaml, Dictionary<string, GitFile> files)
    {
        var node = AsMapping(yaml, "node");
        var id = ReadGuid(node, "id", "node");
        var nodeName = ReadString(node, "name", "node") ?? string.Empty;
        var position = AsMapping(Required(node, "position", $"node '{nodeName}'"), "position");
        var style = ReadString(node, "style", "node");

        JsonNode? spec = null;
        if (ReadString(node, "spec", "node") is { Length: > 0 } specPath)
        {
            if (!files.TryGetValue(specPath, out var specFile))
            {
                throw new CommandValidationException(
                    $"Node '{nodeName}' references missing spec file '{specPath}'."
                );
            }

            spec = ReadSpec(specFile, specPath, files);
        }

        return new DelegateWorkflowNode
        {
            Id = id,
            Name = nodeName,
            Position = new DelegateNodePosition
            {
                X = ReadDouble(position, "x"),
                Y = ReadDouble(position, "y"),
            },
            Inputs = ReadSequence(node, "inputs").Select(ReadPort).ToList(),
            Outputs = ReadSequence(node, "outputs").Select(ReadPort).ToList(),
            Definition = new DelegateNodeDefinition { Style = style, Spec = spec },
        };
    }

    static JsonNode? ReadSpec(GitFile specFile, string specPath, Dictionary<string, GitFile> files)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(specFile.ReadText()));
        }
        catch (YamlException ex)
        {
            throw new CommandValidationException($"{specPath} is not valid YAML: {ex.Message}");
        }

        if (stream.Documents.Count == 0 || YamlToJson(stream.Documents[0].RootNode) is not { } spec)
        {
            return null;
        }

        if (spec is not JsonObject specObject)
        {
            return spec;
        }

        var directory = specPath.Contains('/') ? specPath[..specPath.LastIndexOf('/')] : "";
        string Load(string relative)
        {
            var fullPath = directory.Length == 0 ? relative : $"{directory}/{relative}";
            return files.TryGetValue(fullPath, out var file)
                ? file.ReadText()
                : throw new CommandValidationException(
                    $"{specPath} references missing transformer file '{relative}'."
                );
        }

        if (specObject[InputTransformerFilesKey] is JsonObject references)
        {
            var transformers = new JsonObject();
            foreach (var (portId, relative) in references)
            {
                if (relative is JsonValue relativeValue && relativeValue.TryGetValue<string>(out var path))
                {
                    transformers[portId] = Load(path);
                }
            }

            specObject.Remove(InputTransformerFilesKey);
            specObject[DelegateNodeDefaults.InputTransformersKey] = transformers;
        }

        if (
            specObject[OutputTransformerFileKey] is JsonValue outputRef
            && outputRef.TryGetValue<string>(out var outputPath)
        )
        {
            specObject.Remove(OutputTransformerFileKey);
            specObject[DelegateNodeDefaults.OutputTransformerKey] = Load(outputPath);
        }

        if (specObject[GateBodyFileKey] is JsonValue gateRef && gateRef.TryGetValue<string>(out var gatePath))
        {
            specObject.Remove(GateBodyFileKey);
            specObject[DelegateNodeDefaults.GateBodyKey] = Load(gatePath);
        }

        return specObject;
    }

    static DelegateWorkflowPort ReadPort(YamlNode yaml)
    {
        var port = AsMapping(yaml, "port");
        return new DelegateWorkflowPort
        {
            Id = ReadGuid(port, "id", "port"),
            Name = ReadString(port, "name", "port") ?? string.Empty,
            Schema = ReadString(port, "schema", "port") ?? DelegateNodeDefaults.UnknownSchema,
        };
    }

    static object? PortToYaml(DelegateWorkflowPort port) =>
        new Dictionary<string, object?>
        {
            ["id"] = port.Id.ToString(),
            ["name"] = port.Name,
            ["schema"] = port.Schema,
        };

    static object? JsonToYaml(JsonNode? node) =>
        node switch
        {
            null => null,
            JsonObject obj => obj.ToDictionary(
                property => property.Key,
                property => JsonToYaml(property.Value)
            ),
            JsonArray array => array.Select(JsonToYaml).ToList(),
            JsonValue value => value.GetValueKind() switch
            {
                JsonValueKind.String => value.GetValue<string>(),
                JsonValueKind.True => true,
                JsonValueKind.False => false,
                JsonValueKind.Number => NumberToYaml(value),
                _ => null,
            },
            _ => null,
        };

    static object NumberToYaml(JsonValue value)
    {
        var element = JsonSerializer.SerializeToElement(value);
        return element.TryGetInt64(out var l) ? l : element.GetDouble();
    }

    static JsonNode? YamlToJson(YamlNode node) =>
        node switch
        {
            YamlMappingNode mapping => new JsonObject(
                mapping.Children.Select(child =>
                    KeyValuePair.Create(
                        ((YamlScalarNode)child.Key).Value ?? string.Empty,
                        YamlToJson(child.Value)
                    )
                )
            ),
            YamlSequenceNode sequence => new JsonArray(sequence.Children.Select(YamlToJson).ToArray()),
            YamlScalarNode scalar => ScalarToJson(scalar),
            _ => null,
        };

    static JsonNode? ScalarToJson(YamlScalarNode scalar)
    {
        var text = scalar.Value;
        if (scalar.Style != ScalarStyle.Plain)
        {
            return JsonValue.Create(text);
        }

        if (text is null or "" or "~" or "null")
        {
            return null;
        }

        if (text is "true" or "false")
        {
            return JsonValue.Create(text == "true");
        }

        if (long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var l))
        {
            return JsonValue.Create(l);
        }

        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var d))
        {
            return JsonValue.Create(d);
        }

        return JsonValue.Create(text);
    }

    static YamlMappingNode ParseMapping(string text, string path)
    {
        var stream = new YamlStream();
        try
        {
            stream.Load(new StringReader(text));
        }
        catch (YamlException ex)
        {
            throw new CommandValidationException($"{path} is not valid YAML: {ex.Message}");
        }

        if (stream.Documents.Count == 0 || stream.Documents[0].RootNode is not YamlMappingNode root)
        {
            throw new CommandValidationException($"{path} must contain a YAML mapping.");
        }

        return root;
    }

    static YamlMappingNode AsMapping(YamlNode node, string what) =>
        node as YamlMappingNode
        ?? throw new CommandValidationException($"Expected a mapping for {what}.");

    static YamlNode Required(YamlMappingNode mapping, string key, string what) =>
        mapping.Children.TryGetValue(key, out var value)
            ? value
            : throw new CommandValidationException($"Missing '{key}' on {what}.");

    static IEnumerable<YamlNode> ReadSequence(YamlMappingNode mapping, string key)
    {
        if (!mapping.Children.TryGetValue(key, out var value))
        {
            return [];
        }

        return value switch
        {
            YamlSequenceNode sequence => sequence.Children,
            YamlScalarNode { Value: null or "" or "~" } => [],
            _ => throw new CommandValidationException($"'{key}' must be a list."),
        };
    }

    static string? ReadString(YamlMappingNode mapping, string key, string what)
    {
        if (!mapping.Children.TryGetValue(key, out var value))
        {
            return null;
        }

        return value is YamlScalarNode scalar
            ? scalar.Value
            : throw new CommandValidationException($"'{key}' on {what} must be a string.");
    }

    static Guid ReadGuid(YamlMappingNode mapping, string key, string what) =>
        Guid.TryParse(ReadString(mapping, key, what), out var id)
            ? id
            : throw new CommandValidationException($"'{key}' on {what} must be a GUID.");

    static double ReadDouble(YamlMappingNode mapping, string key) =>
        mapping.Children.TryGetValue(key, out var value)
        && value is YamlScalarNode scalar
        && double.TryParse(scalar.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var d)
            ? d
            : throw new CommandValidationException($"'{key}' must be a number.");

    static readonly ISerializer Serializer = new SerializerBuilder()
        .WithQuotingNecessaryStrings()
        .DisableAliases()
        .Build();
}
