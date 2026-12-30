using System.Diagnostics;
using System.Text.Json.Nodes;

namespace Orchestraion.DelegateWorkflow.Execution;

public sealed record TransformerResult(JsonNode? Value, string? Error)
{
    public bool Succeeded => Error is null;
}

public interface INodeTransformerRunner
{
    /// <summary>Runs an input transformer: <c>{ input, portName }</c> to a work item <c>{ data, workspace? }</c>.</summary>
    Task<TransformerResult> RunInputTransformer(
        string body,
        JsonNode? input,
        string portName,
        CancellationToken cancellationToken = default
    );

    /// <summary>Runs an output transformer: <c>{ output, input, portName, workspace }</c> to the node's value.</summary>
    Task<TransformerResult> RunOutputTransformer(
        string body,
        JsonNode? output,
        JsonNode? input,
        string portName,
        string? workspace,
        CancellationToken cancellationToken = default
    );
}

/// <summary>
/// Runs transformer bodies with a host-side Node one-shot in a temp directory. The body exports
/// <c>handler</c> (or <c>default</c>) taking one argument object; its return value is the result.
/// </summary>
public sealed class NodeTransformerRunner : INodeTransformerRunner
{
    public const int DefaultTimeoutMs = 10_000;

    public Task<TransformerResult> RunInputTransformer(
        string body,
        JsonNode? input,
        string portName,
        CancellationToken cancellationToken = default
    ) =>
        Run(
            body,
            new JsonObject { ["input"] = input?.DeepClone(), ["portName"] = portName },
            "input transformer",
            cancellationToken
        );

    public Task<TransformerResult> RunOutputTransformer(
        string body,
        JsonNode? output,
        JsonNode? input,
        string portName,
        string? workspace,
        CancellationToken cancellationToken = default
    ) =>
        Run(
            body,
            new JsonObject
            {
                ["output"] = output?.DeepClone(),
                ["input"] = input?.DeepClone(),
                ["portName"] = portName,
                ["workspace"] = workspace,
            },
            "output transformer",
            cancellationToken
        );

    internal async Task<TransformerResult> Run(
        string body,
        JsonObject args,
        string label,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? environment = null
    )
    {
        var workDir = Path.Combine(Path.GetTempPath(), "orchestraion-transformer-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);
        try
        {
            var runnerPath = Path.Combine(workDir, "run.mjs");
            var resultPath = Path.Combine(workDir, "result.json");
            await File.WriteAllTextAsync(Path.Combine(workDir, "body.mjs"), body, cancellationToken);
            await File.WriteAllTextAsync(Path.Combine(workDir, "args.json"), args.ToJsonString(), cancellationToken);
            await File.WriteAllTextAsync(runnerPath, RunnerScript, cancellationToken);

            using var process = new Process();
            process.StartInfo.FileName = _nodeExecutable;
            process.StartInfo.ArgumentList.Add(runnerPath);
            process.StartInfo.WorkingDirectory = workDir;
            process.StartInfo.RedirectStandardError = true;
            process.StartInfo.RedirectStandardOutput = true;
            process.StartInfo.UseShellExecute = false;
            process.StartInfo.CreateNoWindow = true;
            foreach (var (key, value) in environment ?? new Dictionary<string, string>())
            {
                process.StartInfo.Environment[key] = value;
            }

            if (!process.Start())
            {
                return new TransformerResult(null, $"failed to start '{_nodeExecutable}'");
            }

            var stderrTask = process.StandardError.ReadToEndAsync(cancellationToken);
            var stdoutTask = process.StandardOutput.ReadToEndAsync(cancellationToken);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(_timeout);
            try
            {
                await process.WaitForExitAsync(timeoutCts.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // already exited
                }

                return new TransformerResult(null, $"{label} timed out after {_timeout}");
            }

            var stderr = await stderrTask;
            await stdoutTask;
            if (process.ExitCode != 0)
            {
                var detail = string.IsNullOrWhiteSpace(stderr) ? $"exit {process.ExitCode}" : stderr.Trim();
                return new TransformerResult(null, $"{label} failed: {detail}");
            }

            if (!File.Exists(resultPath))
            {
                return new TransformerResult(null, $"{label} did not produce a result");
            }

            try
            {
                var envelope = JsonNode.Parse(await File.ReadAllTextAsync(resultPath, cancellationToken));
                return new TransformerResult(envelope?["value"]?.DeepClone(), null);
            }
            catch (Exception ex) when (ex is System.Text.Json.JsonException)
            {
                return new TransformerResult(null, $"{label} result is not JSON: {ex.Message}");
            }
        }
        finally
        {
            try
            {
                Directory.Delete(workDir, recursive: true);
            }
            catch (IOException)
            {
                // best effort cleanup
            }
        }
    }

    const string RunnerScript = """
        import { readFile, writeFile } from 'node:fs/promises'

        const args = JSON.parse(await readFile('./args.json', 'utf8'))
        const mod = await import('./body.mjs')
        const handler = mod.handler ?? mod.default
        if (typeof handler !== 'function') {
          throw new Error('body must export handler (or default) as a function')
        }
        const value = await handler(args)
        await writeFile('./result.json', JSON.stringify({ value: value ?? null }) + '\n')
        """;

    readonly string _nodeExecutable;
    readonly TimeSpan _timeout;

    public NodeTransformerRunner(string? nodeExecutable = null, TimeSpan? timeout = null)
    {
        _nodeExecutable = string.IsNullOrWhiteSpace(nodeExecutable) ? "node" : nodeExecutable;
        _timeout = timeout ?? TimeSpan.FromMilliseconds(DefaultTimeoutMs);
    }
}
