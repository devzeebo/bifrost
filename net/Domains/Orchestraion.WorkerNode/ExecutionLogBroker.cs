using System.Collections.Concurrent;
using System.Text;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;

namespace Orchestraion.WorkerNode;

public interface IExecutionLogBroker
{
    void RegisterRun(Guid runId, Guid workItemId, ExecutionLogPaths paths);
    void CompleteRun(Guid runId);
    Task Subscribe(SubscribeRunExecutionLogApi.Command command);
    Task Unsubscribe(UnsubscribeRunExecutionLogApi.Command command);
}

public sealed record ExecutionLogPaths(
    string StdoutPath,
    string StderrPath,
    string? TranscriptDirectory
);

/// <summary>
/// Tracks in-flight runs and on-demand file tails that publish <see cref="RunExecutionLogChunk"/>.
/// </summary>
public sealed class ExecutionLogBroker(IOrchestraionBus bus, WorkerNodeIdentity identity)
    : IExecutionLogBroker,
        IAsyncDisposable
{
    public const int BacklogBytes = 64 * 1024;
    static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(250);

    readonly ConcurrentDictionary<Guid, RunTailState> _runs = new();

    public void RegisterRun(Guid runId, Guid workItemId, ExecutionLogPaths paths)
    {
        var state = _runs.GetOrAdd(
            runId,
            _ => new RunTailState(runId, workItemId, paths)
        );
        state.UpdatePaths(paths);
        // Pending subscribers may have arrived before RegisterRun.
        _ = state.EnsureTailing(PublishChunk, identity.Id);
    }

    public void CompleteRun(Guid runId)
    {
        if (!_runs.TryRemove(runId, out var state))
        {
            return;
        }

        state.Stop();
        _ = PublishEnded(state);
    }

    public Task Subscribe(SubscribeRunExecutionLogApi.Command command)
    {
        if (command.WorkerId != identity.Id)
        {
            return Task.CompletedTask;
        }

        var state = _runs.GetOrAdd(
            command.RunId,
            _ => new RunTailState(command.RunId, command.WorkItemId, paths: null)
        );
        state.AddSubscriber(command.SubscriberId);
        return state.EnsureTailing(PublishChunk, identity.Id);
    }

    public Task Unsubscribe(UnsubscribeRunExecutionLogApi.Command command)
    {
        if (command.WorkerId != identity.Id)
        {
            return Task.CompletedTask;
        }

        if (!_runs.TryGetValue(command.RunId, out var state))
        {
            return Task.CompletedTask;
        }

        state.RemoveSubscriber(command.SubscriberId);
        if (state.SubscriberCount == 0)
        {
            state.StopTailing();
        }

        return Task.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var pair in _runs)
        {
            pair.Value.Stop();
        }

        _runs.Clear();
        await Task.CompletedTask.ConfigureAwait(false);
    }

    async Task PublishChunk(RunExecutionLogChunk chunk)
    {
        await bus.Publish(chunk).ConfigureAwait(false);
    }

    async Task PublishEnded(RunTailState state)
    {
        await bus.Publish(
                new RunExecutionLogEnded
                {
                    RunId = state.RunId,
                    WorkItemId = state.WorkItemId,
                    WorkerId = identity.Id,
                }
            )
            .ConfigureAwait(false);
    }

    sealed class RunTailState(Guid runId, Guid workItemId, ExecutionLogPaths? paths)
    {
        readonly object _gate = new();
        readonly HashSet<Guid> _subscribers = [];
        CancellationTokenSource? _tailCts;
        Task? _tailTask;
        ExecutionLogPaths? _paths = paths;
        long _stdoutSequence;
        long _stderrSequence;
        long _transcriptSequence;

        public Guid RunId { get; } = runId;
        public Guid WorkItemId { get; } = workItemId;
        public int SubscriberCount
        {
            get
            {
                lock (_gate)
                {
                    return _subscribers.Count;
                }
            }
        }

        public void UpdatePaths(ExecutionLogPaths paths)
        {
            lock (_gate)
            {
                _paths = paths;
            }
        }

        public void AddSubscriber(Guid subscriberId)
        {
            lock (_gate)
            {
                _subscribers.Add(subscriberId);
            }
        }

        public void RemoveSubscriber(Guid subscriberId)
        {
            lock (_gate)
            {
                _subscribers.Remove(subscriberId);
            }
        }

        public Task EnsureTailing(Func<RunExecutionLogChunk, Task> publish, Guid workerId)
        {
            lock (_gate)
            {
                if (_subscribers.Count == 0 || _paths is null)
                {
                    return Task.CompletedTask;
                }

                if (_tailTask is { IsCompleted: false })
                {
                    return Task.CompletedTask;
                }

                _tailCts = new CancellationTokenSource();
                var paths = _paths;
                var ct = _tailCts.Token;
                _tailTask = Task.Run(
                    () => TailLoop(paths, publish, workerId, ct),
                    CancellationToken.None
                );
            }

            return Task.CompletedTask;
        }

        public void StopTailing()
        {
            CancellationTokenSource? cts;
            lock (_gate)
            {
                cts = _tailCts;
                _tailCts = null;
                _tailTask = null;
            }

            cts?.Cancel();
            cts?.Dispose();
        }

        public void Stop()
        {
            StopTailing();
            lock (_gate)
            {
                _subscribers.Clear();
            }
        }

        async Task TailLoop(
            ExecutionLogPaths paths,
            Func<RunExecutionLogChunk, Task> publish,
            Guid workerId,
            CancellationToken cancellationToken
        )
        {
            var stdout = new StreamCursor(paths.StdoutPath);
            var stderr = new StreamCursor(paths.StderrPath);
            StreamCursor? transcript = null;
            string? transcriptPath = null;

            try
            {
                await SendBacklog(stdout, "stdout", () => ++_stdoutSequence, publish, workerId)
                    .ConfigureAwait(false);
                await SendBacklog(stderr, "stderr", () => ++_stderrSequence, publish, workerId)
                    .ConfigureAwait(false);

                while (!cancellationToken.IsCancellationRequested)
                {
                    await Drain(stdout, "stdout", () => ++_stdoutSequence, publish, workerId, backlog: false)
                        .ConfigureAwait(false);
                    await Drain(stderr, "stderr", () => ++_stderrSequence, publish, workerId, backlog: false)
                        .ConfigureAwait(false);

                    var nextTranscript = ResolveTranscriptPath(paths.TranscriptDirectory);
                    if (nextTranscript is not null && nextTranscript != transcriptPath)
                    {
                        transcriptPath = nextTranscript;
                        transcript = new StreamCursor(transcriptPath);
                        await SendBacklog(
                                transcript,
                                "transcript",
                                () => ++_transcriptSequence,
                                publish,
                                workerId
                            )
                            .ConfigureAwait(false);
                    }
                    else if (transcript is not null)
                    {
                        await Drain(
                                transcript,
                                "transcript",
                                () => ++_transcriptSequence,
                                publish,
                                workerId,
                                backlog: false
                            )
                            .ConfigureAwait(false);
                    }

                    await Task.Delay(PollInterval, cancellationToken).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // subscriber refcount dropped or run completed
            }
        }

        async Task SendBacklog(
            StreamCursor cursor,
            string stream,
            Func<long> nextSequence,
            Func<RunExecutionLogChunk, Task> publish,
            Guid workerId
        )
        {
            var text = cursor.ReadBacklog(BacklogBytes);
            if (text.Length == 0)
            {
                return;
            }

            await publish(
                    new RunExecutionLogChunk
                    {
                        RunId = RunId,
                        WorkItemId = WorkItemId,
                        WorkerId = workerId,
                        Stream = stream,
                        Sequence = nextSequence(),
                        Text = text,
                        Backlog = true,
                    }
                )
                .ConfigureAwait(false);
        }

        async Task Drain(
            StreamCursor cursor,
            string stream,
            Func<long> nextSequence,
            Func<RunExecutionLogChunk, Task> publish,
            Guid workerId,
            bool backlog
        )
        {
            var text = cursor.ReadNew();
            if (text.Length == 0)
            {
                return;
            }

            await publish(
                    new RunExecutionLogChunk
                    {
                        RunId = RunId,
                        WorkItemId = WorkItemId,
                        WorkerId = workerId,
                        Stream = stream,
                        Sequence = nextSequence(),
                        Text = text,
                        Backlog = backlog,
                    }
                )
                .ConfigureAwait(false);
        }

        static string? ResolveTranscriptPath(string? directory)
        {
            if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            {
                return null;
            }

            return Directory
                .EnumerateFiles(directory, "*.jsonl")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .FirstOrDefault();
        }
    }

    sealed class StreamCursor(string path)
    {
        long _position;
        string _pending = "";

        public string ReadBacklog(int maxBytes)
        {
            if (!File.Exists(path))
            {
                return "";
            }

            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite
            );
            var length = stream.Length;
            var start = Math.Max(0, length - maxBytes);
            stream.Position = start;
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: false);
            var text = reader.ReadToEnd();
            _position = length;
            if (start > 0)
            {
                var newline = text.IndexOf('\n');
                if (newline >= 0 && newline + 1 < text.Length)
                {
                    text = text[(newline + 1)..];
                }
            }

            return text;
        }

        public string ReadNew()
        {
            if (!File.Exists(path))
            {
                return "";
            }

            using var stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite
            );
            if (stream.Length < _position)
            {
                _position = 0;
                _pending = "";
            }

            if (stream.Length == _position)
            {
                return "";
            }

            stream.Position = _position;
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, bufferSize: 4096, leaveOpen: false);
            var chunk = reader.ReadToEnd();
            _position = stream.Position;
            if (chunk.Length == 0)
            {
                return "";
            }

            var combined = _pending + chunk;
            var lastNewline = combined.LastIndexOf('\n');
            if (lastNewline < 0)
            {
                _pending = combined;
                return "";
            }

            var complete = combined[..(lastNewline + 1)];
            _pending = combined[(lastNewline + 1)..];
            return complete;
        }
    }
}
