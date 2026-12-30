using System.Text.Json.Nodes;
using Orchestraion.Wake.Contracts;

namespace Orchestraion.Workflows.Execution;

public interface IGateScriptRunner
{
    Task<GateScriptResult> Run(
        string body,
        JsonObject inputs,
        Guid workItemId = default,
        Guid nodeId = default,
        CancellationToken cancellationToken = default
    );
}

public sealed record GateScriptResult(bool Ready, JsonObject? Outputs, string? Error)
{
    /// <summary>Wake the engine should publish while this gate is not ready.</summary>
    public GateWakeArm? Arm { get; init; }
}

/// <summary>
/// Runs gate bodies with a host-side Node one-shot. Gates must stay cheap (polled at 1 Hz).
/// </summary>
public sealed class NodeGateScriptRunner : IGateScriptRunner
{
    public const int DefaultTimeoutMs = 5_000;

    readonly string _nodeExecutable;
    readonly TimeSpan _timeout;

    public NodeGateScriptRunner(string? nodeExecutable = null, TimeSpan? timeout = null)
    {
        _nodeExecutable = string.IsNullOrWhiteSpace(nodeExecutable) ? "node" : nodeExecutable;
        _timeout = timeout ?? TimeSpan.FromMilliseconds(DefaultTimeoutMs);
    }

    public async Task<GateScriptResult> Run(
        string body,
        JsonObject inputs,
        Guid workItemId = default,
        Guid nodeId = default,
        CancellationToken cancellationToken = default
    )
    {
        var workDir = Path.Combine(Path.GetTempPath(), "orchestraion-gate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        try
        {
            var bodyPath = Path.Combine(workDir, "body.mjs");
            var argsPath = Path.Combine(workDir, "args.json");
            var runnerPath = Path.Combine(workDir, "run.mjs");
            var outputsPath = Path.Combine(workDir, "result.json");

            await File.WriteAllTextAsync(bodyPath, body, cancellationToken).ConfigureAwait(false);
            await File.WriteAllTextAsync(
                    argsPath,
                    new JsonObject
                    {
                        ["inputs"] = inputs.DeepClone(),
                        ["workItemId"] = workItemId.ToString("D"),
                        ["nodeId"] = nodeId.ToString("D"),
                    }.ToJsonString(),
                    cancellationToken
                )
                .ConfigureAwait(false);
            await File.WriteAllTextAsync(
                    runnerPath,
                    """
                    import { readFile, writeFile } from 'node:fs/promises'

                    const args = JSON.parse(await readFile('./args.json', 'utf8'))
                    const mod = await import('./body.mjs')
                    const handler = mod.handler ?? mod.default
                    if (typeof handler !== 'function') {
                      throw new Error('gate body must export handler (or default) as a function')
                    }
                    const result = await handler(args)
                    await writeFile('./result.json', JSON.stringify(result ?? null) + '\n')
                    """,
                    cancellationToken
                )
                .ConfigureAwait(false);

            using var process = new System.Diagnostics.Process();
            process.StartInfo.FileName = _nodeExecutable;
            process.StartInfo.ArgumentList.Add(runnerPath);
            process.StartInfo.WorkingDirectory = workDir;
            process.StartInfo.RedirectStandardError = true;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.CreateNoWindow = true;

            if (!process.Start())
            {
                return new GateScriptResult(false, null, $"failed to start '{_nodeExecutable}'");
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_timeout);
            try
            {
                await process.WaitForExitAsync(timeoutCts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch
                {
                    // best effort
                }

                return new GateScriptResult(false, null, $"gate script timed out after {_timeout}");
            }

            var stderr = await process.StandardError.ReadToEndAsync(cancellationToken)
                .ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                var detail = string.IsNullOrWhiteSpace(stderr) ? $"exit {process.ExitCode}" : stderr.Trim();
                return new GateScriptResult(false, null, detail);
            }

            if (!File.Exists(outputsPath))
            {
                return new GateScriptResult(false, null, "gate script did not write result.json");
            }

            var text = await File.ReadAllTextAsync(outputsPath, cancellationToken)
                .ConfigureAwait(false);
            JsonNode? parsed;
            try
            {
                parsed = JsonNode.Parse(text);
            }
            catch (Exception ex)
            {
                return new GateScriptResult(false, null, $"gate result is not JSON: {ex.Message}");
            }

            if (parsed is not JsonObject resultObj)
            {
                return new GateScriptResult(
                    false,
                    null,
                    "gate script must return an object with ready?: boolean and outputs?: object"
                );
            }

            var ready = true;
            if (
                resultObj.TryGetPropertyValue("ready", out var readyNode)
                && readyNode is not null
                && readyNode.GetValueKind() == System.Text.Json.JsonValueKind.False
            )
            {
                ready = false;
            }
            else if (
                resultObj.TryGetPropertyValue("ready", out readyNode)
                && readyNode is not null
                && readyNode.GetValueKind() == System.Text.Json.JsonValueKind.True
            )
            {
                ready = true;
            }
            else if (resultObj.ContainsKey("ready"))
            {
                return new GateScriptResult(false, null, "gate 'ready' must be a boolean when present");
            }

            JsonObject? outputs = null;
            if (
                resultObj.TryGetPropertyValue("outputs", out var outputsNode)
                && outputsNode is JsonObject outputsObj
            )
            {
                outputs = outputsObj.DeepClone().AsObject();
            }

            if (!GateWakeArmParser.TryRead(resultObj, out var arm, out var armError))
            {
                return new GateScriptResult(false, null, armError);
            }

            return new GateScriptResult(ready, outputs, null) { Arm = arm };
        }
        finally
        {
            try
            {
                Directory.Delete(workDir, recursive: true);
            }
            catch
            {
                // best effort cleanup
            }
        }
    }
}
