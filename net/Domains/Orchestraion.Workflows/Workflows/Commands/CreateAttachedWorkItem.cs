using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.Workflows.Content;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Execution;
using Orchestraion.Workflows.ValueObjects;
using Orchestraion.WorkItems.Contracts;
using Marten;
using Wolverine;
using Wolverine.Http;

namespace Orchestraion.Workflows.Commands;

public static class CreateAttachedWorkItemHandler
{
    public static async Task Validate(
        CreateAttachedWorkItemApi.Command command,
        IQuerySession session,
        WorkflowResolver resolver,
        CancellationToken cancellationToken
    )
    {
        ResolvedWorkflow workflow;
        try
        {
            workflow = await resolver.ResolvePublished(
                session,
                command.WorkflowId,
                cancellationToken
            );
        }
        catch (NotFoundException)
        {
            throw new CommandValidationException(
                $"Workflow {command.WorkflowId} does not exist."
            );
        }

        WorkflowStartability.EnsureStartable(workflow);
    }

    [WolverinePost("/create-attached-work-item"), EmptyResponse]
    public static async Task Handle(
        CreateAttachedWorkItemApi.Command command,
        IOrchestraionBus bus,
        IMessageBus local
    )
    {
        await EnsureLedger(command, bus).ConfigureAwait(false);

        try
        {
            await bus.Request<CreateTrackedWorkItemApi.Command, Unit>(
                new CreateTrackedWorkItemApi.Command
                {
                    Id = command.WorkItemId,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = "track attached workflow root",
                    ScheduleDispatch = false,
                }
            );
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.Validation)
        {
            throw new CommandValidationException(ex.Error.Message);
        }

        await local
            .PublishAsync(new AdvanceWorkflowExecution { RootWorkItemId = command.WorkItemId })
            .ConfigureAwait(false);
    }

    static async Task EnsureLedger(CreateAttachedWorkItemApi.Command command, IOrchestraionBus bus)
    {
        GetWorkItemApi.Response? existing = null;
        try
        {
            existing = await bus.Request<GetWorkItemApi.Query, GetWorkItemApi.Response>(
                new GetWorkItemApi.Query { Id = command.WorkItemId }
            );
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
        {
            // create below
        }

        if (existing is not null)
        {
            if (!WorkItemInputDefaults.IsAttachedWorkflowRoot(existing.Metadata))
            {
                throw new CommandValidationException(
                    $"Work item {command.WorkItemId} exists but is not an attached workflow root."
                );
            }

            if (
                !WorkItemInputDefaults.TryReadAttachedWorkflowId(
                    existing.Metadata,
                    out var workflowId
                )
                || workflowId != command.WorkflowId
            )
            {
                throw new CommandValidationException(
                    $"Work item {command.WorkItemId} is attached to a different workflow."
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
                    Metadata = WorkItemInputDefaults.AttachmentMetadata(
                        command.WorkflowId,
                        command.Workspace,
                        command.ParentWorkItemId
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
