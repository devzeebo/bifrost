using Orchestraion.DelegateWorkflow.Aggregate;
using Orchestraion.DelegateWorkflow.Events;
using Marten;

namespace Orchestraion.DelegateWorkflow.Commands;

public static class DeleteDelegateWorkflowHandler
{
    [WolverinePost("/delete-delegate-workflow"), EmptyResponse]
    public static async Task Handle(
        DeleteDelegateWorkflowApi.Command command,
        IDocumentSession session
    )
    {
        var stream = await session.Events.FetchForWriting<DelegateWorkflowDefinition>(command.Id);
        if (stream.Aggregate is not { IsDeleted: false })
        {
            throw new NotFoundException($"Delegate workflow {command.Id} not found.");
        }

        stream.AppendOne(new DelegateWorkflowDeleted());
    }
}
