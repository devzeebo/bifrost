using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.Runs.Projections;
using Orchestraion.TrackedWorkItems.Projections;
using Marten;

namespace Orchestraion.Runs;

public interface IRunExecutionLogHub
{
    Task Accept(HttpContext context, Guid runId);
    Task BroadcastChunk(RunExecutionLogChunk chunk);
    Task BroadcastEnded(RunExecutionLogEnded ended);
}

public sealed class RunExecutionLogHub(IServiceScopeFactory scopes) : IRunExecutionLogHub
{
    static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    readonly ConcurrentDictionary<Guid, RunSubscribers> _runs = new();

    public async Task Accept(HttpContext context, Guid runId)
    {
        if (!context.WebSockets.IsWebSocketRequest)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Expected WebSocket upgrade.").ConfigureAwait(false);
            return;
        }

        await using var scope = scopes.CreateAsyncScope();
        var session = scope.ServiceProvider.GetRequiredService<IQuerySession>();
        var bus = scope.ServiceProvider.GetRequiredService<IOrchestraionBus>();

        var run = await session.LoadAsync<RunView.Model>(runId).ConfigureAwait(false);
        if (run is null)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var item = await session
            .LoadAsync<TrackedWorkItemView.Model>(run.WorkItemId)
            .ConfigureAwait(false);
        if (item?.HolderId is null)
        {
            context.Response.StatusCode = StatusCodes.Status409Conflict;
            await context
                .Response.WriteAsync("Run is not held by a worker; live logs unavailable.")
                .ConfigureAwait(false);
            return;
        }

        var workerId = item.HolderId.Value;
        var subscriberId = Guid.NewGuid();
        using var socket = await context.WebSockets.AcceptWebSocketAsync().ConfigureAwait(false);

        var subscribers = _runs.GetOrAdd(runId, _ => new RunSubscribers());
        var channel = subscribers.Add(subscriberId, socket);

        try
        {
            await bus.Request<SubscribeRunExecutionLogApi.Command, Unit>(
                    new SubscribeRunExecutionLogApi.Command
                    {
                        WorkerId = workerId,
                        WorkItemId = run.WorkItemId,
                        RunId = runId,
                        SubscriberId = subscriberId,
                    },
                    context.RequestAborted
                )
                .ConfigureAwait(false);

            // Keep the socket open until the client disconnects or the server closes it.
            var buffer = new byte[4];
            while (
                socket.State == WebSocketState.Open
                && !context.RequestAborted.IsCancellationRequested
            )
            {
                var result = await socket
                    .ReceiveAsync(buffer, context.RequestAborted)
                    .ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
        {
            // client gone
        }
        finally
        {
            subscribers.Remove(subscriberId);
            if (subscribers.IsEmpty)
            {
                _runs.TryRemove(runId, out _);
            }

            try
            {
                await bus.Request<UnsubscribeRunExecutionLogApi.Command, Unit>(
                        new UnsubscribeRunExecutionLogApi.Command
                        {
                            WorkerId = workerId,
                            WorkItemId = run.WorkItemId,
                            RunId = runId,
                            SubscriberId = subscriberId,
                        }
                    )
                    .ConfigureAwait(false);
            }
            catch
            {
                // best-effort unsubscribe
            }

            if (socket.State is WebSocketState.Open or WebSocketState.CloseReceived)
            {
                try
                {
                    await socket
                        .CloseAsync(
                            WebSocketCloseStatus.NormalClosure,
                            "done",
                            CancellationToken.None
                        )
                        .ConfigureAwait(false);
                }
                catch
                {
                    // ignore
                }
            }

            _ = channel;
        }
    }

    public Task BroadcastChunk(RunExecutionLogChunk chunk) =>
        Broadcast(chunk.RunId, new { type = "chunk", chunk });

    public Task BroadcastEnded(RunExecutionLogEnded ended) =>
        Broadcast(ended.RunId, new { type = "ended", ended });

    async Task Broadcast(Guid runId, object frame)
    {
        if (!_runs.TryGetValue(runId, out var subscribers))
        {
            return;
        }

        var json = JsonSerializer.Serialize(frame, JsonOptions);
        var bytes = Encoding.UTF8.GetBytes(json);
        await subscribers.FanOut(bytes).ConfigureAwait(false);
    }

    sealed class RunSubscribers
    {
        readonly ConcurrentDictionary<Guid, WebSocket> _sockets = new();

        public bool IsEmpty => _sockets.IsEmpty;

        public WebSocket Add(Guid subscriberId, WebSocket socket)
        {
            _sockets[subscriberId] = socket;
            return socket;
        }

        public void Remove(Guid subscriberId) => _sockets.TryRemove(subscriberId, out _);

        public async Task FanOut(byte[] bytes)
        {
            foreach (var pair in _sockets)
            {
                var socket = pair.Value;
                if (socket.State != WebSocketState.Open)
                {
                    _sockets.TryRemove(pair.Key, out _);
                    continue;
                }

                try
                {
                    await socket
                        .SendAsync(
                            bytes,
                            WebSocketMessageType.Text,
                            endOfMessage: true,
                            CancellationToken.None
                        )
                        .ConfigureAwait(false);
                }
                catch
                {
                    _sockets.TryRemove(pair.Key, out _);
                }
            }
        }
    }
}
