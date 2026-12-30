using System.Collections.Concurrent;

namespace Orchestraion.Capabilities.Evals;

public sealed class EvalRunCancellation
{
    readonly ConcurrentDictionary<Guid, CancellationTokenSource> _sources = new();

    public CancellationToken GetToken(Guid suiteRunId) =>
        _sources.GetOrAdd(suiteRunId, static _ => new CancellationTokenSource()).Token;

    public void Cancel(Guid suiteRunId)
    {
        var cts = _sources.GetOrAdd(suiteRunId, static _ => new CancellationTokenSource());
        cts.Cancel();
    }

    public void Complete(Guid suiteRunId)
    {
        if (_sources.TryRemove(suiteRunId, out var cts))
        {
            cts.Dispose();
        }
    }
}
