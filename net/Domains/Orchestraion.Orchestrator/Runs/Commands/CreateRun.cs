using System.Text.Json.Nodes;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Runs.Aggregate;
using Orchestraion.Runs.Events;
using Orchestraion.Runs.Projections;
using Orchestraion.TrackedWorkItems.Dispatch;
using Marten;
using Npgsql;
using Wolverine;
using Wolverine.Marten;

namespace Orchestraion.Runs.Commands;

public static class CreateRunHandler
{
    public static async Task Validate(CreateRunApi.Command command, IQuerySession session)
    {
        if (await session.LoadAsync<RunView.Model>(command.Id) is not null)
        {
            throw new CommandValidationException($"Run {command.Id} already exists.");
        }

        if (command.Expected is { Count: > 0 })
        {
            throw new CommandValidationException("Run no longer matches the expected state.");
        }
    }

    [WolverinePost("/create-run"), EmptyResponse]
    public static async Task<(IStartStream Stream, OutgoingMessages Cascades)> Handle(
        CreateRunApi.Command command,
        IDocumentSession session
    )
    {
        await session.BeginTransactionAsync(CancellationToken.None);
        await AcquireWorkItemLock(session, command.WorkItemId);

        var positions = await session
            .Query<RunView.Model>()
            .Where(x => x.WorkItemId == command.WorkItemId)
            .Select(x => x.Position)
            .ToListAsync();
        var position = positions.Count == 0 ? 1 : positions.Max() + 1;

        var stream = MartenOps.StartStream<Run>(
            command.Id,
            new RunCreated
            {
                Id = command.Id,
                WorkItemId = command.WorkItemId,
                Position = position,
                CreatedAt = DateTimeOffset.UtcNow,
                Data = command.Data?.DeepClone() ?? new JsonObject(),
                Metadata = command.Metadata is null
                    ? new JsonObject()
                    : (JsonObject)command.Metadata.DeepClone()!,
                Actor = command.Actor,
                Reason = command.Reason,
            }
        );

        var cascades = new OutgoingMessages
        {
            new DeliverClaimedWork
            {
                WorkItemId = command.WorkItemId,
                RunId = command.Id,
            },
        };

        return (stream, cascades);
    }

    static async Task AcquireWorkItemLock(IDocumentSession session, Guid workItemId)
    {
        await using var command = new NpgsqlCommand(
            "select pg_advisory_xact_lock(hashtextextended($1::text, 0))"
        );
        command.Parameters.AddWithValue(workItemId);
        await session.ExecuteAsync(command, CancellationToken.None);
    }
}
