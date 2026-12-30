using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Git;
using Orchestraion.Workflows.ValueObjects;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Serialization;

namespace Orchestraion.Workflows.Content;

/// <summary>
/// Maps a workflow directory in a git repository to and from the in-memory graph.
/// <code>
/// workflow.yaml                 name, nodes (ports, position, style, spec file), connections
/// nodes/&lt;nodeId&gt;/spec.yaml      node definition spec
/// nodes/&lt;nodeId&gt;/body.mjs       script node body (referenced from spec.yaml as bodyFile)
/// </code>
/// </summary>
public static class WorkflowDirectoryCodec
{
    public const string WorkflowFile = "workflow.yaml";
    public const string BodyFileKey = "bodyFile";
    const string DefaultBodyFile = "body.mjs";

    public sealed record Content(
        string Name,
        IReadOnlyList<WorkflowNode> Nodes,
        IReadOnlyList<WorkflowConnection> Connections
    );

    static readonly ISerializer Serializer = new SerializerBuilder()
        .WithQuotingNecessaryStrings()
        .DisableAliases()
        .Build();

    public static Content Read(IReadOnlyList<GitFile> files)
    {
        var byPath = new Dictionary<string, GitFile>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            byPath[file.Path] = file;
        }

        if (!byPath.TryGetValue(WorkflowFile, out var workflowFile))
        {
            throw new CommandValidationException(
                $"Workflow directory is missing {WorkflowFile}."
            );
        }

        var root = ParseMapping(workflowFile.ReadText(), WorkflowFile);
        var name = ReadString(root, "name", WorkflowFile) ?? string.Empty;

        var nodes = new List<WorkflowNode>();
        foreach (var nodeNode in ReadSequence(root, "nodes"))
        {
            nodes.Add(ReadNode(nodeNode, byPath));
        }

        var connections = new List<WorkflowConnection>();
        foreach (var connectionNode in ReadSequence(root, "connections"))
        {
            var connection = AsMapping(connectionNode, "connection");
            connections.Add(
                new WorkflowConnection
                {
                    Id = ReadGuid(connection, "id", "connection"),
                    OutputPortId = ReadGuid(connection, "output", "connection"),
                    InputPortId = ReadGuid(connection, "input", "connection"),
                }
            );
        }

        var graph = WorkflowGraphValidation.Validate(name, nodes, connections);
        return new Content(name.Trim(), graph.Nodes, graph.Connections);
    }

    public static IReadOnlyList<GitFile> Write(
        string name,
        IReadOnlyList<WorkflowNode> nodes,
        IReadOnlyList<WorkflowConnection> connections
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

            if (node.Definition?.Spec is { } spec)
            {
                var directory = $"nodes/{node.Id}";
                var specFile = $"{directory}/spec.yaml";
                entry["spec"] = specFile;
                files.Add(WriteSpec(directory, specFile, spec, node.Definition.Style, files));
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

        files.Insert(0, GitFile.Text(WorkflowFile, Serializer.Serialize(document)));
        return files;
    }

    static GitFile WriteSpec(
        string directory,
        string specFile,
        JsonNode spec,
        string? style,
        List<GitFile> files
    )
    {
        var value = spec.DeepClone();
        if (
            (
                style == DefinitionStyle.Script
                || style == DefinitionStyle.Gate
            )
            && value is JsonObject script
            && script.TryGetPropertyValue("body", out var body)
            && body is JsonValue bodyValue
            && bodyValue.TryGetValue<string>(out var bodyText)
        )
        {
            script.Remove("body");
            var withFileKey = new JsonObject();
            foreach (var property in script)
            {
                withFileKey[property.Key] = property.Value?.DeepClone();
            }

            withFileKey[BodyFileKey] = DefaultBodyFile;
            value = withFileKey;
            files.Add(GitFile.Text($"{directory}/{DefaultBodyFile}", bodyText));
        }

        return GitFile.Text(specFile, Serializer.Serialize(JsonToYaml(value)));
    }

    static WorkflowNode ReadNode(YamlNode yaml, Dictionary<string, GitFile> files)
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

        return new WorkflowNode
        {
            Id = id,
            Name = nodeName,
            Position = new NodePosition
            {
                X = ReadDouble(position, "x"),
                Y = ReadDouble(position, "y"),
            },
            Inputs = ReadSequence(node, "inputs").Select(ReadPort).ToList(),
            Outputs = ReadSequence(node, "outputs").Select(ReadPort).ToList(),
            Definition = new NodeDefinition { Style = style, Spec = spec },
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

        if (stream.Documents.Count == 0)
        {
            return null;
        }

        var spec = YamlToJson(stream.Documents[0].RootNode);
        if (
            spec is JsonObject script
            && script.TryGetPropertyValue(BodyFileKey, out var bodyFile)
            && bodyFile is JsonValue bodyFileValue
            && bodyFileValue.TryGetValue<string>(out var bodyFilePath)
        )
        {
            var directory = specPath.Contains('/') ? specPath[..specPath.LastIndexOf('/')] : "";
            var fullPath = directory.Length == 0 ? bodyFilePath : $"{directory}/{bodyFilePath}";
            if (!files.TryGetValue(fullPath, out var body))
            {
                throw new CommandValidationException(
                    $"{specPath} references missing body file '{bodyFilePath}'."
                );
            }

            script.Remove(BodyFileKey);
            script["body"] = body.ReadText();
        }

        return spec;
    }

    static WorkflowPort ReadPort(YamlNode yaml)
    {
        var port = AsMapping(yaml, "port");
        return new WorkflowPort
        {
            Id = ReadGuid(port, "id", "port"),
            Name = ReadString(port, "name", "port") ?? string.Empty,
            Schema = ReadString(port, "schema", "port") ?? "unknown",
        };
    }

    static object? PortToYaml(WorkflowPort port) =>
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
            JsonValue value => ScalarToYaml(value),
            _ => null,
        };

    static object? ScalarToYaml(JsonValue value) =>
        value.GetValueKind() switch
        {
            JsonValueKind.String => value.GetValue<string>(),
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => NumberToYaml(value),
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

        if (
            double.TryParse(
                text,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var d
            )
        )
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
        && double.TryParse(
            scalar.Value,
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
            out var d
        )
            ? d
            : throw new CommandValidationException($"'{key}' must be a number.");
}
