using System.Text.Json.Nodes;
using Orchestraion.WorkItems.Aggregate;
using Orchestraion.WorkItems.Events;
using Orchestraion.WorkItems.Projections;
using Marten;
using Wolverine.Marten;

namespace Orchestraion.WorkItems.Commands;

public static class CreateWorkItemHandler
{
    public static async Task Validate(CreateWorkItemApi.Command command, IQuerySession session)
    {
        if (await session.LoadAsync<WorkItemView.Model>(command.Id) is not null)
        {
            throw new CommandValidationException($"Work item {command.Id} already exists.");
        }

        if (command.Expected is { Count: > 0 })
        {
            throw new CommandValidationException("Work item no longer matches the expected state.");
        }
    }

    [WolverinePost("/create-work-item"), EmptyResponse]
    public static IStartStream Handle(CreateWorkItemApi.Command command) =>
        MartenOps.StartStream<WorkItem>(
            command.Id,
            new WorkItemCreated
            {
                Id = command.Id,
                Data = command.Data,
                Status = command.Status,
                Metadata = command.Metadata is null
                    ? null
                    : (JsonObject)command.Metadata.DeepClone()!,
                Actor = command.Actor,
                Reason = command.Reason,
            }
        );
}
