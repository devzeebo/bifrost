using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Secrets.Contracts;
using Orchestraion.Wake.Contracts;

namespace Orchestraion.DelegateWorkflow.Execution;

public sealed record DelegateGateResult(bool Ready, JsonObject? Outputs, string? Error)
{
    /// <summary><see cref="Navigate"/> value that lets the router pick from <see cref="Allowed"/>.</summary>
    public const string DecideNavigation = "decide";

    /// <summary>Target node id or name to go to next, or <see cref="DecideNavigation"/>; null routes normally.</summary>
    public string? Navigate { get; init; }

    /// <summary>Node ids or names the router may pick from when <see cref="Navigate"/> is <see cref="DecideNavigation"/>.</summary>
    public IReadOnlyList<string>? Allowed { get; init; }

    /// <summary>Wake the engine should publish while this gate is not ready.</summary>
    public GateWakeArm? Arm { get; init; }

    public bool Succeeded => Error is null;
}

public interface IDelegateGateScriptRunner
{
    /// <summary>
    /// Runs a gate body: <c>{ inputs, workItemId, nodeId }</c> to
    /// <c>{ ready?, outputs?, arm? }</c>, where maps are keyed by port name.
    /// </summary>
    Task<DelegateGateResult> Run(
        string body,
        JsonObject inputs,
        Guid workItemId = default,
        Guid nodeId = default,
        CancellationToken cancellationToken = default
    );
}

/// <summary>
/// Runs delegate gate bodies with a host-side Node one-shot. Gates are re-run until ready, so they
/// must stay cheap. A missing <c>ready</c> means ready. With a bus, each run gets its own secrets
/// socket so the body can call <c>withSecret</c> from <c>/opt/orchestraion/secrets.mjs</c>.
/// </summary>
public sealed class NodeDelegateGateScriptRunner : IDelegateGateScriptRunner
{
    public const int DefaultTimeoutMs = 15_000;

    public async Task<DelegateGateResult> Run(
        string body,
        JsonObject inputs,
        Guid workItemId = default,
        Guid nodeId = default,
        CancellationToken cancellationToken = default
    )
    {
        await using var secrets = _bus is null
            ? null
            : await SecretSocketBroker.Start(Guid.NewGuid(), _bus, cancellationToken);
        var result = await _runner.Run(
            body,
            new JsonObject
            {
                ["inputs"] = inputs.DeepClone(),
                ["workItemId"] = workItemId.ToString("D"),
                ["nodeId"] = nodeId.ToString("D"),
            },
            "gate script",
            cancellationToken,
            secrets is null
                ? null
                : new Dictionary<string, string> { [SecretSocketBroker.SocketEnvironmentVariable] = secrets.SocketPath }
        );
        if (!result.Succeeded)
        {
            return new DelegateGateResult(false, null, result.Error);
        }

        if (result.Value is not JsonObject answer)
        {
            return new DelegateGateResult(
                false,
                null,
                "gate script must return an object with ready?: boolean and outputs?: object"
            );
        }

        var ready = true;
        if (answer.TryGetPropertyValue("ready", out var readyNode) && readyNode is not null)
        {
            switch (readyNode.GetValueKind())
            {
                case JsonValueKind.True:
                    break;
                case JsonValueKind.False:
                    ready = false;
                    break;
                default:
                    return new DelegateGateResult(false, null, "gate 'ready' must be a boolean when present");
            }
        }

        JsonObject? outputs = null;
        if (answer.TryGetPropertyValue("outputs", out var outputsNode) && outputsNode is not null)
        {
            if (outputsNode is not JsonObject outputsObject)
            {
                return new DelegateGateResult(false, null, "gate 'outputs' must be an object when present");
            }

            outputs = outputsObject.DeepClone().AsObject();
        }

        string? navigate = null;
        if (answer.TryGetPropertyValue("navigate", out var navigateNode) && navigateNode is not null)
        {
            if (navigateNode.GetValueKind() != JsonValueKind.String || navigateNode.GetValue<string>().Trim() is not { Length: > 0 } text)
            {
                return new DelegateGateResult(false, null, "gate 'navigate' must be a non-empty string when present");
            }

            navigate = text;
        }

        List<string>? allowed = null;
        if (answer.TryGetPropertyValue("allowed", out var allowedNode) && allowedNode is not null)
        {
            if (
                allowedNode is not JsonArray items
                || items.Count == 0
                || items.Any(i => i is null || i.GetValueKind() != JsonValueKind.String || i.GetValue<string>().Trim().Length == 0)
            )
            {
                return new DelegateGateResult(false, null, "gate 'allowed' must be a non-empty array of node names or ids");
            }

            allowed = [.. items.Select(i => i!.GetValue<string>().Trim())];
        }

        var deciding = string.Equals(navigate, DelegateGateResult.DecideNavigation, StringComparison.OrdinalIgnoreCase);
        if (deciding && allowed is null)
        {
            return new DelegateGateResult(false, null, "gate 'navigate: \"decide\"' requires 'allowed'");
        }

        if (!deciding && allowed is not null)
        {
            return new DelegateGateResult(false, null, "gate 'allowed' requires 'navigate: \"decide\"'");
        }

        if (!GateWakeArmParser.TryRead(answer, out var arm, out var armError))
        {
            return new DelegateGateResult(false, null, armError);
        }

        return new DelegateGateResult(ready, outputs, null)
        {
            Navigate = deciding ? DelegateGateResult.DecideNavigation : navigate,
            Allowed = allowed,
            Arm = arm,
        };
    }

    readonly NodeTransformerRunner _runner;
    readonly IOrchestraionBus? _bus;

    public NodeDelegateGateScriptRunner(
        IOrchestraionBus? bus = null,
        string? nodeExecutable = null,
        TimeSpan? timeout = null
    )
    {
        _bus = bus;
        _runner = new NodeTransformerRunner(nodeExecutable, timeout ?? TimeSpan.FromMilliseconds(DefaultTimeoutMs));
    }
}
