using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.Ai;

namespace Orchestraion.DelegateWorkflow.Execution;

public sealed record RoutingCandidate(string Key, string Name, string? Description);

public sealed record RoutingRequest
{
    public required Guid RootWorkItemId { get; init; }
    public required string DelegateWorkflowName { get; init; }
    public required IReadOnlyList<RoutingCandidate> Candidates { get; init; }
    public JsonNode? CurrentValue { get; init; }
    public JsonNode? InitialData { get; init; }
    public IReadOnlyList<DelegateExecutionState.Step> Steps { get; init; } = [];
}

public sealed class RoutingException(string message) : Exception(message);

public interface IDelegateWorkflowRouter
{
    /// <summary>Asks which candidate runs next. Throws <see cref="RoutingException"/> on an unusable answer.</summary>
    Task<DelegateExecutionState.Decision> SelectNext(
        RoutingRequest request,
        CancellationToken cancellationToken = default
    );
}

/// <summary>Routes with a structured-output model call returning <c>{ workflow, reasoning }</c>.</summary>
public sealed class ModelDelegateWorkflowRouter(IModelClient model) : IDelegateWorkflowRouter
{
    public const string Question =
        "These are the available workflows to execute. This is the current state. Which workflow should we execute next?";

    public const string FormatName = "delegate_workflow_route";

    public async Task<DelegateExecutionState.Decision> SelectNext(
        RoutingRequest request,
        CancellationToken cancellationToken = default
    )
    {
        var keys = request.Candidates.Select(c => c.Key).ToList();
        ModelResponse response;
        try
        {
            response = await model.CreateResponse(
                new ModelRequest
                {
                    SessionId = request.RootWorkItemId.ToString("N"),
                    Input = [JsonSerializer.SerializeToElement(new { type = "message", role = "user", content = Prompt(request) })],
                    Tools = [],
                    TextFormat = new TextFormat
                    {
                        Name = FormatName,
                        Strict = true,
                        Schema = Schema(keys),
                    },
                },
                cancellationToken
            );
        }
        catch (ModelClientException ex)
        {
            throw new RoutingException($"Routing model call failed: {ex.Message}");
        }

        JsonObject answer;
        try
        {
            answer = JsonNode.Parse(response.OutputText) as JsonObject
                ?? throw new RoutingException("Routing answer is not a JSON object.");
        }
        catch (JsonException ex)
        {
            throw new RoutingException($"Routing answer is not valid JSON: {ex.Message}");
        }

        var workflow = answer["workflow"] is JsonValue w && w.GetValueKind() == JsonValueKind.String
            ? w.GetValue<string>()
            : throw new RoutingException("Routing answer is missing 'workflow'.");
        if (!keys.Contains(workflow, StringComparer.Ordinal))
        {
            throw new RoutingException(
                $"Routing answer chose '{workflow}', which is not one of the candidates: {string.Join(", ", keys)}."
            );
        }

        var reasoning = answer["reasoning"] is JsonValue r && r.GetValueKind() == JsonValueKind.String
            ? r.GetValue<string>().Trim()
            : "";
        return new DelegateExecutionState.Decision { Workflow = workflow, Reasoning = reasoning };
    }

    public static JsonElement Schema(IReadOnlyList<string> keys) =>
        JsonSerializer.SerializeToElement(
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["workflow"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["enum"] = new JsonArray(keys.Select(k => (JsonNode?)JsonValue.Create(k)).ToArray()),
                        ["description"] = "Id of the workflow (or gate) to execute next, or \"output\" to finish with the current state.",
                    },
                    ["reasoning"] = new JsonObject
                    {
                        ["type"] = "string",
                        ["description"] = "3-5 sentences explaining why this workflow needs to run next.",
                    },
                },
                ["required"] = new JsonArray("workflow", "reasoning"),
                ["additionalProperties"] = false,
            }
        );

    public static string Prompt(RoutingRequest request)
    {
        var candidates = new JsonArray(
            request
                .Candidates.Select(c =>
                    (JsonNode?)
                        new JsonObject
                        {
                            ["workflow"] = c.Key,
                            ["name"] = c.Name,
                            ["description"] = c.Description,
                        }
                )
                .ToArray()
        );
        var state = new JsonObject
        {
            ["currentValue"] = request.CurrentValue?.DeepClone(),
            ["steps"] = new JsonArray(
                request
                    .Steps.Select(s =>
                        (JsonNode?)
                            new JsonObject
                            {
                                ["index"] = s.Index,
                                ["node"] = s.NodeName,
                                ["workflowId"] = s.WorkflowId?.ToString("D"),
                                ["output"] = s.Output?.DeepClone(),
                                ["reasoning"] = s.Decision?.Reasoning,
                            }
                    )
                    .ToArray()
            ),
        };
        var pretty = new JsonSerializerOptions { WriteIndented = true };
        return $"""
            {Question}

            Delegate workflow: {request.DelegateWorkflowName}

            Available workflows:
            {candidates.ToJsonString(pretty)}

            Current state:
            {state.ToJsonString(pretty)}

            Initial work item data:
            {request.InitialData?.ToJsonString(pretty) ?? "null"}

            Answer with the chosen workflow id (or "output") and 3-5 sentences of reasoning.
            """;
    }
}
