using Orchestraion.DelegateWorkflow.Content;
using Orchestraion.MessageBus;
using Orchestraion.TypeSchema;
using Orchestraion.Workflows.Contracts;

namespace Orchestraion.DelegateWorkflow.ValueObjects;

/// <summary>Reads input and output types of workflows referenced by execute-workflow nodes.</summary>
public interface ISubWorkflowCatalog
{
    Task<IReadOnlyDictionary<Guid, SubWorkflowShape>> Load(
        IEnumerable<Guid> workflowIds,
        CancellationToken cancellationToken = default
    );
}

public sealed class BusSubWorkflowCatalog(IOrchestraionBus bus) : ISubWorkflowCatalog
{
    public async Task<IReadOnlyDictionary<Guid, SubWorkflowShape>> Load(
        IEnumerable<Guid> workflowIds,
        CancellationToken cancellationToken = default
    )
    {
        var result = new Dictionary<Guid, SubWorkflowShape>();
        foreach (var id in workflowIds.Distinct())
        {
            try
            {
                var workflow = await bus.Request<GetWorkflowApi.Query, GetWorkflowApi.Response>(
                    new GetWorkflowApi.Query { Id = id },
                    cancellationToken
                );
                result[id] = SubWorkflowShapes.From(workflow);
            }
            catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
            {
                // Missing workflows are reported by validation.
            }
        }

        return result;
    }
}

public static class SubWorkflowShapes
{
    public static SubWorkflowShape From(GetWorkflowApi.Response workflow)
    {
        var entry = workflow.Nodes.FirstOrDefault(WorkItemInputDefaults.IsWorkItemInput);
        var inputSchema =
            entry?.Definition?.Spec?["inputSchema"] is { } raw
            && TypeScriptTypeSchema.TryCoerceToTypeScript(raw, out var typescript, out _)
                ? typescript
                : WorkItemInputDefaults.DefaultInputSchema;
        var output = workflow.Nodes.FirstOrDefault(WorkflowOutputDefaults.IsWorkflowOutput);
        var outputSchema = output?.Inputs.FirstOrDefault()?.Schema ?? WorkflowOutputDefaults.DefaultSchema;
        return new SubWorkflowShape(workflow.Id, workflow.Name, inputSchema, outputSchema);
    }
}

public static class DelegateWorkflowValidation
{
    extension(ISubWorkflowCatalog catalog)
    {
        /// <summary>Full validation including sub-workflow type checks.</summary>
        public async Task<DelegateWorkflowGraphValidation.Result> Validate(
            string name,
            IReadOnlyList<DelegateWorkflowNode>? nodes,
            IReadOnlyList<DelegateWorkflowConnection>? connections,
            CancellationToken cancellationToken = default
        )
        {
            var structural = DelegateWorkflowGraphValidation.Validate(name, nodes, connections);
            var ids = structural
                .Nodes.Where(DelegateNodeDefaults.IsExecuteWorkflow)
                .Select(n => DelegateNodeDefaults.ReadWorkflowId(n)!.Value);
            var shapes = await catalog.Load(ids, cancellationToken);
            return DelegateWorkflowGraphValidation.Validate(
                name,
                structural.Nodes,
                structural.Connections,
                shapes
            );
        }
    }
}
