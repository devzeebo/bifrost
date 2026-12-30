using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.WorkerNode;
using Shouldly;

namespace Orchestraion.Tests.WorkerNode;

public class ExecutionLogBrokerTests
{
    [Fact]
    public async Task subscribe_publishes_backlog_then_new_stdout_chunks()
    {
        var workerId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var workItemId = Guid.NewGuid();
        var bus = new RecordingBus();
        await using var broker = new ExecutionLogBroker(
            bus,
            new WorkerNodeIdentity { Id = workerId }
        );

        var dir = Path.Combine(Path.GetTempPath(), "orchestraion-log-tail-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var stdoutPath = Path.Combine(dir, "stdout.log");
            var stderrPath = Path.Combine(dir, "stderr.log");
            await File.WriteAllTextAsync(stdoutPath, "hello backlog\n");
            await File.WriteAllTextAsync(stderrPath, "");

            broker.RegisterRun(
                runId,
                workItemId,
                new ExecutionLogPaths(stdoutPath, stderrPath, TranscriptDirectory: null)
            );

            await broker.Subscribe(
                new SubscribeRunExecutionLogApi.Command
                {
                    WorkerId = workerId,
                    WorkItemId = workItemId,
                    RunId = runId,
                    SubscriberId = Guid.NewGuid(),
                }
            );

            await WaitFor(
                () => bus.Published.OfType<RunExecutionLogChunk>().Any(c => c.Backlog),
                TimeSpan.FromSeconds(3)
            );

            var backlog = bus.Published.OfType<RunExecutionLogChunk>().ShouldHaveSingleItem();
            backlog.Stream.ShouldBe("stdout");
            backlog.Text.ShouldContain("hello backlog");
            backlog.Backlog.ShouldBeTrue();
            backlog.Sequence.ShouldBe(1);

            await File.AppendAllTextAsync(stdoutPath, "live line\n");

            await WaitFor(
                () =>
                    bus.Published.OfType<RunExecutionLogChunk>()
                        .Any(c => !c.Backlog && c.Text.Contains("live line")),
                TimeSpan.FromSeconds(3)
            );

            var live = bus
                .Published.OfType<RunExecutionLogChunk>()
                .Single(c => !c.Backlog);
            live.Stream.ShouldBe("stdout");
            live.Text.ShouldContain("live line");
            live.Sequence.ShouldBe(2);
        }
        finally
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch
            {
                // best-effort cleanup
            }
        }
    }

    [Fact]
    public async Task complete_run_publishes_ended()
    {
        var workerId = Guid.NewGuid();
        var runId = Guid.NewGuid();
        var workItemId = Guid.NewGuid();
        var bus = new RecordingBus();
        await using var broker = new ExecutionLogBroker(
            bus,
            new WorkerNodeIdentity { Id = workerId }
        );

        var dir = Path.Combine(Path.GetTempPath(), "orchestraion-log-end-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var stdoutPath = Path.Combine(dir, "stdout.log");
            var stderrPath = Path.Combine(dir, "stderr.log");
            await File.WriteAllTextAsync(stdoutPath, "");
            await File.WriteAllTextAsync(stderrPath, "");

            broker.RegisterRun(
                runId,
                workItemId,
                new ExecutionLogPaths(stdoutPath, stderrPath, TranscriptDirectory: null)
            );
            broker.CompleteRun(runId);

            await WaitFor(
                () => bus.Published.OfType<RunExecutionLogEnded>().Any(),
                TimeSpan.FromSeconds(2)
            );

            var ended = bus.Published.OfType<RunExecutionLogEnded>().ShouldHaveSingleItem();
            ended.RunId.ShouldBe(runId);
            ended.WorkItemId.ShouldBe(workItemId);
            ended.WorkerId.ShouldBe(workerId);
        }
        finally
        {
            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch
            {
                // best-effort cleanup
            }
        }
    }

    [Fact]
    public async Task wrong_worker_id_is_ignored()
    {
        var bus = new RecordingBus();
        await using var broker = new ExecutionLogBroker(
            bus,
            new WorkerNodeIdentity { Id = Guid.NewGuid() }
        );

        await broker.Subscribe(
            new SubscribeRunExecutionLogApi.Command
            {
                WorkerId = Guid.NewGuid(),
                WorkItemId = Guid.NewGuid(),
                RunId = Guid.NewGuid(),
                SubscriberId = Guid.NewGuid(),
            }
        );

        bus.Published.ShouldBeEmpty();
    }

    static async Task WaitFor(Func<bool> predicate, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (predicate())
            {
                return;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("condition not met in time");
    }

    sealed class RecordingBus : IOrchestraionBus
    {
        public List<object> Published { get; } = [];

        public Task<TResponse> Request<TRequest, TResponse>(
            TRequest request,
            CancellationToken cancellationToken = default
        ) => throw new NotSupportedException();

        public Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
        {
            Published.Add(@event!);
            return Task.CompletedTask;
        }
    }
}
