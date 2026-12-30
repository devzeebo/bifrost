using Orchestraion.DelegateWorkflow.Content;
using Orchestraion.DelegateWorkflow.Execution;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.WorkItems.Contracts;
using Marten;
using Wolverine;

namespace Orchestraion.DelegateWorkflow.Commands;

public static class CreateAttachedDelegateWorkItemHandler
{
    public static async Task Validate(
        CreateAttachedDelegateWorkItemApi.Command command,
        IQuerySession session,
        DelegateWorkflowResolver resolver,
        CancellationToken cancellationToken
    )
    {
        try
        {
            await resolver.ResolvePublished(session, command.DelegateWorkflowId, cancellationToken);
        }
        catch (NotFoundException)
        {
            throw new CommandValidationException(
                $"Delegate workflow {command.DelegateWorkflowId} does not exist."
            );
        }
    }

    [WolverinePost("/create-attached-delegate-work-item"), EmptyResponse]
    public static async Task Handle(
        CreateAttachedDelegateWorkItemApi.Command command,
        IOrchestraionBus bus,
        IMessageBus local
    )
    {
        await EnsureLedger(command, bus).ConfigureAwait(false);
        await AttachedDelegateRoots.Track(bus, command.WorkItemId, "track delegate workflow root");
        await local
            .PublishAsync(new AdvanceDelegateWorkflowExecution { RootWorkItemId = command.WorkItemId })
            .ConfigureAwait(false);
    }

    static async Task EnsureLedger(CreateAttachedDelegateWorkItemApi.Command command, IOrchestraionBus bus)
    {
        var existing = await bus.TryGetLedger(command.WorkItemId);
        if (existing is not null)
        {
            if (
                !DelegateWorkItemDefaults.TryReadDelegateWorkflowId(existing.Metadata, out var id)
                || id != command.DelegateWorkflowId
            )
            {
                throw new CommandValidationException(
                    $"Work item {command.WorkItemId} exists but is not a root of delegate workflow {command.DelegateWorkflowId}."
                );
            }

            return;
        }

        try
        {
            await bus.Request<CreateWorkItemApi.Command, Unit>(
                new CreateWorkItemApi.Command
                {
                    Id = command.WorkItemId,
                    Data = command.Data,
                    Status = command.Status,
                    Metadata = DelegateWorkItemDefaults.AttachmentMetadata(
                        command.DelegateWorkflowId,
                        command.Workspace
                    ),
                    Actor = command.Actor,
                    Reason = command.Reason,
                }
            );
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.Validation)
        {
            throw new CommandValidationException(ex.Error.Message);
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
        {
            throw new NotFoundException(ex.Error.Message);
        }
    }
}
