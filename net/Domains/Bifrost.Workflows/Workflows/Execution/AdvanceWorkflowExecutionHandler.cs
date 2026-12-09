using System.Text.Json.Nodes;
using Bifrost.MessageBus;
using Bifrost.Orchestrator.Contracts;
using Bifrost.Rpc;
using Bifrost.Workflows.Content;
using Bifrost.Workflows.Contracts;
using Bifrost.Workflows.Projections;
using Bifrost.WorkItems.Contracts;
using Marten;
using Wolverine;

namespace Bifrost.Workflows.Execution;

public static class AdvanceWorkflowExecutionHandler
{
    public static async Task Handle(
        AdvanceWorkflowExecution message,
        IQuerySession session,
        WorkflowResolver resolver,
        IBifrostBus bus
    )
    {
        GetTrackedWorkItemApi.Response root;
        try
        {
            root = await bus.Request<GetTrackedWorkItemApi.Query, GetTrackedWorkItemApi.Response>(
                new GetTrackedWorkItemApi.Query { Id = message.RootWorkItemId }
            );
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
        {
            throw new CommandValidationException(
                $"Tracked work item {message.RootWorkItemId} was not found."
            );
        }

        if (
            root.Status
            is TrackedWorkItemStatuses.Succeeded
                or TrackedWorkItemStatuses.Failed
                or TrackedWorkItemStatuses.Canceled
        )
        {
            return;
        }

        var beganExecuting = false;
        GetWorkItemApi.Response ledger;
        try
        {
            ledger = await bus.Request<GetWorkItemApi.Query, GetWorkItemApi.Response>(
                new GetWorkItemApi.Query { Id = message.RootWorkItemId }
            );
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
        {
            await FailRoot(
                    bus,
                    message.RootWorkItemId,
                    $"Attached work item {message.RootWorkItemId} was not found on the ledger."
                )
                .ConfigureAwait(false);
            return;
        }

        var snapshot = WorkflowSnapshot.TryRead(ledger.Metadata);
        if (snapshot is null)
        {
            if (
                !WorkItemInputDefaults.TryReadAttachedWorkflowId(
                    ledger.Metadata,
                    out var workflowId
                )
            )
            {
                return;
            }

            try
            {
                snapshot = WorkflowSnapshot.FromResolved(
                    await resolver.ResolvePublished(session, workflowId)
                );
            }
            catch (NotFoundException)
            {
                try
                {
                    var response = await bus.Request<GetWorkflowApi.Query, GetWorkflowApi.Response>(
                        new GetWorkflowApi.Query { Id = workflowId }
                    );
                    snapshot = WorkflowSnapshot.FromResponse(response);
                }
                catch (BusException ex)
                    when (ex.Error.Code is BusErrorCodes.NotFound or BusErrorCodes.Validation)
                {
                    await FailRoot(
                            bus,
                            message.RootWorkItemId,
                            $"Workflow {workflowId} no longer resolves; cannot start the attached work item."
                        )
                        .ConfigureAwait(false);
                    return;
                }
            }
            catch (CommandValidationException ex)
            {
                await FailRoot(bus, message.RootWorkItemId, ex.Message).ConfigureAwait(false);
                return;
            }

            var workItemInput = WorkflowGraphNavigation.RequireWorkItemInput(snapshot);
            var inputSchema = WorkflowGraphNavigation.RequireInputSchema(workItemInput);
            JsonNode? expandedInput;
            try
            {
                expandedInput = await RepositoryInputExpansion
                    .Expand(ledger.Data, inputSchema, bus)
                    .ConfigureAwait(false);
            }
            catch (CommandValidationException ex)
            {
                await FailRoot(bus, message.RootWorkItemId, ex.Message).ConfigureAwait(false);
                return;
            }

            if (!WorkflowInputSchema.TryEvaluate(expandedInput, inputSchema, out var schemaDetail))
            {
                var detail = string.IsNullOrWhiteSpace(schemaDetail)
                    ? "instance does not satisfy schema"
                    : schemaDetail;
                await FailRoot(
                        bus,
                        message.RootWorkItemId,
                        $"Work item data does not satisfy workflow '{snapshot.Name}' input type: {detail}"
                    )
                    .ConfigureAwait(false);
                return;
            }

            var mintedWorkflowRunId = Guid.NewGuid();
            var metadata = ledger.Metadata.DeepClone().AsObject();
            metadata[WorkItemInputDefaults.MetadataWorkflowSnapshotKey] = snapshot.ToJson();
            metadata[WorkItemInputDefaults.MetadataWorkflowVersionKey] = snapshot.Version;
            metadata[WorkItemInputDefaults.MetadataWorkflowRunIdKey] =
                mintedWorkflowRunId.ToString("D");
            metadata[WorkItemInputDefaults.MetadataWorkspaceKey] =
                mintedWorkflowRunId.ToString("D");

            await bus.Request<ReplaceWorkItemMetadataApi.Command, Unit>(
                    new ReplaceWorkItemMetadataApi.Command
                    {
                        Id = message.RootWorkItemId,
                        Metadata = metadata,
                        Actor = WorkItemLifecycleActors.Orchestrator,
                        Reason = "snapshot workflow shape at start",
                    }
                )
                .ConfigureAwait(false);

            if (root.Status == TrackedWorkItemStatuses.Pending)
            {
                await bus.Request<BeginExecutingTrackedWorkItemApi.Command, Unit>(
                        new BeginExecutingTrackedWorkItemApi.Command
                        {
                            Id = message.RootWorkItemId,
                            Actor = WorkItemLifecycleActors.Orchestrator,
                            Reason = "begin attached workflow execution",
                            Expected = new JsonObject
                            {
                                ["status"] = TrackedWorkItemStatuses.Pending,
                            },
                        }
                    )
                    .ConfigureAwait(false);
                beganExecuting = true;
            }

            ledger = await bus.Request<GetWorkItemApi.Query, GetWorkItemApi.Response>(
                new GetWorkItemApi.Query { Id = message.RootWorkItemId }
            );
            snapshot = WorkflowSnapshot.TryRead(ledger.Metadata) ?? snapshot;
        }
        else if (root.Status == TrackedWorkItemStatuses.Pending)
        {
            await bus.Request<BeginExecutingTrackedWorkItemApi.Command, Unit>(
                    new BeginExecutingTrackedWorkItemApi.Command
                    {
                        Id = message.RootWorkItemId,
                        Actor = WorkItemLifecycleActors.Orchestrator,
                        Reason = "begin attached workflow execution",
                        Expected = new JsonObject { ["status"] = TrackedWorkItemStatuses.Pending },
                    }
                )
                .ConfigureAwait(false);
            beganExecuting = true;
        }

        if (!beganExecuting)
        {
            root = await bus.Request<GetTrackedWorkItemApi.Query, GetTrackedWorkItemApi.Response>(
                new GetTrackedWorkItemApi.Query { Id = message.RootWorkItemId }
            );
            if (root.Status != TrackedWorkItemStatuses.Executing)
            {
                return;
            }
        }

        var executions = await LoadNodeExecutions(bus, message.RootWorkItemId)
            .ConfigureAwait(false);

        var failed =
            executions.FirstOrDefault(e => e.Tracked.Status == TrackedWorkItemStatuses.Failed)
            ?? executions.FirstOrDefault(e =>
                e.Tracked.Status == TrackedWorkItemStatuses.Canceled
            );
        if (failed is not null)
        {
            var nodeLabel =
                failed.Ledger.Metadata[WorkItemInputDefaults.MetadataNodeNameKey]
                    ?.GetValue<string>()
                ?? failed.Ledger.Metadata[WorkItemInputDefaults.MetadataNodeIdKey]
                    ?.GetValue<string>()
                ?? failed.Ledger.Id.ToString("D");
            var ending = failed.Tracked.Status;
            await AttachedWorkflowChildren
                .CancelNonTerminal(
                    bus,
                    message.RootWorkItemId,
                    WorkItemLifecycleActors.Orchestrator,
                    $"sibling node '{nodeLabel}' ended in {ending}",
                    exceptWorkItemId: failed.Ledger.Id
                )
                .ConfigureAwait(false);

            if (ending == TrackedWorkItemStatuses.Failed)
            {
                await FailRoot(
                        bus,
                        message.RootWorkItemId,
                        $"Node '{nodeLabel}' ended in {ending}."
                    )
                    .ConfigureAwait(false);
            }
            else
            {
                await CancelRootIfExecuting(
                        bus,
                        message.RootWorkItemId,
                        $"Node '{nodeLabel}' ended in {ending}."
                    )
                    .ConfigureAwait(false);
            }

            return;
        }

        Dictionary<Guid, JsonNode?> concludedOutputs;
        try
        {
            concludedOutputs = await BuildConcludedOutputs(bus, snapshot, ledger, executions)
                .ConfigureAwait(false);
        }
        catch (CommandValidationException ex)
        {
            await FailRoot(bus, message.RootWorkItemId, ex.Message).ConfigureAwait(false);
            return;
        }
        var issuedNodeIds = executions
            .Select(e =>
            {
                var raw = e.Ledger.Metadata[WorkItemInputDefaults.MetadataNodeIdKey]
                    ?.GetValue<string>();
                return Guid.TryParse(raw, out var id) ? id : Guid.Empty;
            })
            .Where(id => id != Guid.Empty)
            .ToHashSet();

        var workflowRunId = WorkItemInputDefaults.TryReadWorkflowRunId(
            ledger.Metadata,
            out var existingWorkflowRunId
        )
            ? existingWorkflowRunId
            : message.RootWorkItemId;

        var ready = WorkflowGraphNavigation.ReadyNodes(snapshot, issuedNodeIds, concludedOutputs);
        if (ready.Count > 0)
        {
            foreach (var next in ready)
            {
                await DraftAndScheduleNode(
                        bus,
                        message.RootWorkItemId,
                        workflowRunId,
                        snapshot,
                        next,
                        WorkflowGraphNavigation.BuildIssuedInputs(next, snapshot, concludedOutputs)
                    )
                    .ConfigureAwait(false);
            }

            return;
        }

        if (HasInFlight(executions))
        {
            return;
        }

        if (issuedNodeIds.Count == 0)
        {
            var unnamed = snapshot
                .Nodes.Where(n => !WorkItemInputDefaults.IsWorkItemInput(n))
                .Select(n => string.IsNullOrWhiteSpace(n.Name) ? n.Id.ToString("D") : n.Name)
                .ToArray();
            var named =
                unnamed.Length == 0
                    ? $"Workflow '{snapshot.Name}' has no runnable node after the work-item input."
                    : $"Workflow '{snapshot.Name}' has no runnable node after the work-item input: {string.Join(", ", unnamed)}.";
            await FailRoot(bus, message.RootWorkItemId, named).ConfigureAwait(false);
            return;
        }

        var unissued = snapshot
            .Nodes.Where(n =>
                !WorkItemInputDefaults.IsWorkItemInput(n) && !issuedNodeIds.Contains(n.Id)
            )
            .Select(n => string.IsNullOrWhiteSpace(n.Name) ? n.Id.ToString("D") : n.Name)
            .ToArray();
        if (unissued.Length > 0)
        {
            await FailRoot(
                    bus,
                    message.RootWorkItemId,
                    $"Workflow '{snapshot.Name}' finished with unreachable nodes: {string.Join(", ", unissued)}."
                )
                .ConfigureAwait(false);
            return;
        }

        await bus.Request<SucceedExecutingTrackedWorkItemApi.Command, Unit>(
                new SucceedExecutingTrackedWorkItemApi.Command
                {
                    Id = message.RootWorkItemId,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = "workflow nodes concluded",
                    Expected = new JsonObject { ["status"] = TrackedWorkItemStatuses.Executing },
                }
            )
            .ConfigureAwait(false);
    }

    static async Task FailRoot(IBifrostBus bus, Guid rootId, string reason)
    {
        GetTrackedWorkItemApi.Response tracked;
        try
        {
            tracked = await bus.Request<GetTrackedWorkItemApi.Query, GetTrackedWorkItemApi.Response>(
                new GetTrackedWorkItemApi.Query { Id = rootId }
            );
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
        {
            return;
        }

        if (tracked.Status == TrackedWorkItemStatuses.Pending)
        {
            await bus.Request<BeginExecutingTrackedWorkItemApi.Command, Unit>(
                new BeginExecutingTrackedWorkItemApi.Command
                {
                    Id = rootId,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = "begin attached workflow execution before recording start failure",
                    Expected = new JsonObject { ["status"] = TrackedWorkItemStatuses.Pending },
                }
            );
        }
        else if (tracked.Status != TrackedWorkItemStatuses.Executing)
        {
            return;
        }

        await bus.Request<FailExecutingTrackedWorkItemApi.Command, Unit>(
            new FailExecutingTrackedWorkItemApi.Command
            {
                Id = rootId,
                Actor = WorkItemLifecycleActors.Orchestrator,
                Reason = reason,
                Expected = new JsonObject { ["status"] = TrackedWorkItemStatuses.Executing },
            }
        );
    }

    static async Task CancelRootIfExecuting(IBifrostBus bus, Guid rootId, string reason)
    {
        GetTrackedWorkItemApi.Response tracked;
        try
        {
            tracked = await bus.Request<GetTrackedWorkItemApi.Query, GetTrackedWorkItemApi.Response>(
                new GetTrackedWorkItemApi.Query { Id = rootId }
            );
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
        {
            return;
        }

        if (tracked.Status is TrackedWorkItemStatuses.Canceled)
        {
            return;
        }

        if (tracked.Status != TrackedWorkItemStatuses.Executing)
        {
            return;
        }

        await bus.Request<ApplyCancelTrackedWorkItemApi.Command, Unit>(
            new ApplyCancelTrackedWorkItemApi.Command
            {
                Id = rootId,
                Actor = WorkItemLifecycleActors.Orchestrator,
                Reason = reason,
                Expected = new JsonObject { ["status"] = TrackedWorkItemStatuses.Executing },
            }
        );
    }

    static async Task DraftAndScheduleNode(
        IBifrostBus bus,
        Guid rootWorkItemId,
        Guid workflowRunId,
        WorkflowSnapshot snapshot,
        WorkflowNode node,
        JsonObject issuedInputs
    )
    {
        await EnsureRelationshipType(bus).ConfigureAwait(false);

        var nodeWorkItemId = Guid.NewGuid();
        var data = WorkflowGraphNavigation.BuildNodeWorkItemData(node, issuedInputs);
        var metadata = new JsonObject
        {
            [WorkItemInputDefaults.MetadataWorkflowIdKey] = snapshot.Id.ToString("D"),
            [WorkItemInputDefaults.MetadataWorkflowRunIdKey] = workflowRunId.ToString("D"),
            [WorkItemInputDefaults.MetadataWorkspaceKey] = workflowRunId.ToString("D"),
            [WorkItemInputDefaults.MetadataRootWorkItemIdKey] = rootWorkItemId.ToString("D"),
            [WorkItemInputDefaults.MetadataNodeIdKey] = node.Id.ToString("D"),
            [WorkItemInputDefaults.MetadataNodeNameKey] = node.Name,
            [WorkItemInputDefaults.MetadataIssuedInputsKey] = issuedInputs.DeepClone(),
        };

        await bus.Request<CreateWorkItemApi.Command, Unit>(
                new CreateWorkItemApi.Command
                {
                    Id = nodeWorkItemId,
                    Data = data,
                    Status = TrackedWorkItemStatuses.Pending,
                    Metadata = metadata,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = $"draft node execution '{node.Name}'",
                }
            )
            .ConfigureAwait(false);

        await bus.Request<AddRelationshipApi.Command, Unit>(
                new AddRelationshipApi.Command
                {
                    WorkItemId = nodeWorkItemId,
                    Word = NodeExecutionRelationship.ForwardWord,
                    RelatedWorkItemId = rootWorkItemId,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = "link node execution to attached work item",
                }
            )
            .ConfigureAwait(false);

        await EnsureTracked(bus, nodeWorkItemId, $"schedule node execution '{node.Name}'")
            .ConfigureAwait(false);
    }

    static async Task EnsureTracked(IBifrostBus bus, Guid workItemId, string reason)
    {
        await bus.Request<CreateTrackedWorkItemApi.Command, Unit>(
                new CreateTrackedWorkItemApi.Command
                {
                    Id = workItemId,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = reason,
                }
            )
            .ConfigureAwait(false);
    }

    static async Task EnsureRelationshipType(IBifrostBus bus)
    {
        var listed = await bus.Request<
            ListRelationshipTypesApi.Query,
            ListRelationshipTypesApi.Response
        >(new ListRelationshipTypesApi.Query());

        if (
            listed.Items.Any(i =>
                i.IsActive
                && string.Equals(
                    i.ForwardWord,
                    NodeExecutionRelationship.ForwardWord,
                    StringComparison.Ordinal
                )
            )
        )
        {
            return;
        }

        try
        {
            await bus.Request<DefineRelationshipTypeApi.Command, Unit>(
                new DefineRelationshipTypeApi.Command
                {
                    Id = NodeExecutionRelationship.TypeId,
                    ForwardWord = NodeExecutionRelationship.ForwardWord,
                    InverseWord = NodeExecutionRelationship.InverseWord,
                }
            );
        }
        catch (BusException ex) when (ex.Error.Code == BusErrorCodes.Validation)
        {
            // Race: another advance defined it first.
        }
    }

    static async Task<IReadOnlyList<NodeExecution>> LoadNodeExecutions(
        IBifrostBus bus,
        Guid rootWorkItemId
    )
    {
        var listed = await AttachedWorkflowChildren.List(bus, rootWorkItemId).ConfigureAwait(false);

        var results = new List<NodeExecution>();
        foreach (var item in listed.Items.Where(i => !i.IsDeleted))
        {
            GetTrackedWorkItemApi.Response? tracked = null;
            try
            {
                tracked = await bus.Request<
                    GetTrackedWorkItemApi.Query,
                    GetTrackedWorkItemApi.Response
                >(new GetTrackedWorkItemApi.Query { Id = item.Id });
            }
            catch (BusException ex) when (ex.Error.Code == BusErrorCodes.NotFound)
            {
                // Incomplete draft: ledger exists, track missing — resume below.
            }

            var ledger = await bus.Request<GetWorkItemApi.Query, GetWorkItemApi.Response>(
                new GetWorkItemApi.Query { Id = item.Id }
            );

            var nodeIdRaw = ledger.Metadata[WorkItemInputDefaults.MetadataNodeIdKey]
                ?.GetValue<string>();
            if (!Guid.TryParse(nodeIdRaw, out _))
            {
                if (tracked is null)
                {
                    continue;
                }

                results.Add(new NodeExecution(ledger, tracked));
                continue;
            }

            if (tracked is null)
            {
                var nodeName =
                    ledger.Metadata[WorkItemInputDefaults.MetadataNodeNameKey]?.GetValue<string>()
                    ?? item.Id.ToString("D");
                await EnsureTracked(
                        bus,
                        item.Id,
                        $"resume schedule for incomplete draft '{nodeName}'"
                    )
                    .ConfigureAwait(false);
                tracked = await bus.Request<
                    GetTrackedWorkItemApi.Query,
                    GetTrackedWorkItemApi.Response
                >(new GetTrackedWorkItemApi.Query { Id = item.Id });
            }
            else if (tracked.Status == TrackedWorkItemStatuses.Succeeded)
            {
                // Re-read after status so BuildConcludedOutputs sees post-success data.
                ledger = await bus.Request<GetWorkItemApi.Query, GetWorkItemApi.Response>(
                    new GetWorkItemApi.Query { Id = item.Id }
                );
            }

            results.Add(new NodeExecution(ledger, tracked));
        }

        return results
            .OrderBy(e =>
                e.Ledger.Metadata[WorkItemInputDefaults.MetadataNodeNameKey]?.GetValue<string>()
                ?? e.Ledger.Id.ToString("D")
            )
            .ToList();
    }

    static bool HasInFlight(IReadOnlyList<NodeExecution> executions) =>
        executions.Any(e =>
            e.Tracked.Status
                is TrackedWorkItemStatuses.Pending
                    or TrackedWorkItemStatuses.Claimed
                    or TrackedWorkItemStatuses.Running
                    or TrackedWorkItemStatuses.NeedsAttention
        );

    static async Task<Dictionary<Guid, JsonNode?>> BuildConcludedOutputs(
        IBifrostBus bus,
        WorkflowSnapshot snapshot,
        GetWorkItemApi.Response rootLedger,
        IReadOnlyList<NodeExecution> executions
    )
    {
        var outputs = new Dictionary<Guid, JsonNode?>();
        var workItemInput = WorkflowGraphNavigation.RequireWorkItemInput(snapshot);
        var inputSchema = WorkflowGraphNavigation.RequireInputSchema(workItemInput);
        JsonNode? expandedRootData;
        try
        {
            expandedRootData = await RepositoryInputExpansion
                .Expand(rootLedger.Data, inputSchema, bus)
                .ConfigureAwait(false);
        }
        catch (CommandValidationException ex)
        {
            throw new CommandValidationException(
                $"Could not expand Repository fields on work item input: {ex.Message}"
            );
        }

        foreach (var port in workItemInput.Outputs)
        {
            outputs[port.Id] = expandedRootData?.DeepClone();
        }

        foreach (
            var execution in executions.Where(e =>
                e.Tracked.Status == TrackedWorkItemStatuses.Succeeded
            )
        )
        {
            var nodeIdRaw = execution
                .Ledger.Metadata[WorkItemInputDefaults.MetadataNodeIdKey]
                ?.GetValue<string>();
            if (!Guid.TryParse(nodeIdRaw, out var nodeId))
            {
                continue;
            }

            var node = snapshot.Nodes.FirstOrDefault(n => n.Id == nodeId);
            if (node is null)
            {
                continue;
            }

            JsonObject produced;
            if (
                execution.Ledger.Metadata.TryGetPropertyValue(
                    WorkItemInputDefaults.MetadataProducedOutputsKey,
                    out var existing
                ) && existing is JsonObject existingObj
            )
            {
                produced = existingObj;
            }
            else
            {
                produced = WorkflowGraphNavigation.RecordProducedOutputs(
                    node,
                    execution.Ledger.Data
                );
                var metadata = execution.Ledger.Metadata.DeepClone().AsObject();
                metadata[WorkItemInputDefaults.MetadataProducedOutputsKey] = produced.DeepClone();
                await bus.Request<ReplaceWorkItemMetadataApi.Command, Unit>(
                    new ReplaceWorkItemMetadataApi.Command
                    {
                        Id = execution.Ledger.Id,
                        Metadata = metadata,
                        Actor = WorkItemLifecycleActors.Orchestrator,
                        Reason = "record produced outputs for workflow advancement",
                    }
                );
            }

            foreach (var port in node.Outputs)
            {
                var key = port.Id.ToString("D");
                outputs[port.Id] = produced.TryGetPropertyValue(key, out var value)
                    ? value?.DeepClone()
                    : null;
            }
        }

        return outputs;
    }

    sealed record NodeExecution(
        GetWorkItemApi.Response Ledger,
        GetTrackedWorkItemApi.Response Tracked
    );
}
