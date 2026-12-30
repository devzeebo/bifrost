using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.Workflows.Content;
using Orchestraion.Wake.Contracts;
using Orchestraion.Workflows.Contracts;
using Orchestraion.Workflows.Projections;
using Orchestraion.WorkItems.Contracts;
using Marten;

namespace Orchestraion.Workflows.Execution;

public static class AdvanceWorkflowExecutionHandler
{
    public static readonly TimeSpan GatePollDelay = TimeSpan.FromSeconds(1);

    public static async Task Handle(
        AdvanceWorkflowExecution message,
        IQuerySession session,
        WorkflowResolver resolver,
        IOrchestraionBus bus,
        IGateScriptRunner gates,
        IAdvanceScheduler advances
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
            // Reuse a caller-supplied workspace (e.g. prior clone run) when present.
            if (!WorkItemInputDefaults.TryReadWorkspace(ledger.Metadata, out var existingWorkspace))
            {
                metadata[WorkItemInputDefaults.MetadataWorkspaceKey] =
                    mintedWorkflowRunId.ToString("D");
            }
            else
            {
                metadata[WorkItemInputDefaults.MetadataWorkspaceKey] = existingWorkspace;
            }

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
            await bus.Publish(
                    new WorkItemDescribed
                    {
                        WorkItemId = message.RootWorkItemId,
                        Title = snapshot.Name,
                        Subtitle = WorkItemDescribed.SubtitleFrom(ledger.Data),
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

        var inlineState = InlineExecutionState.Read(ledger.Metadata);
        var waitingBefore = inlineState.WaitingGateIds.ToHashSet();
        Dictionary<Guid, JsonNode?> concludedOutputs;
        try
        {
            concludedOutputs = await BuildConcludedOutputs(
                    bus,
                    snapshot,
                    ledger,
                    executions,
                    inlineState
                )
                .ConfigureAwait(false);
        }
        catch (CommandValidationException ex)
        {
            await FailRoot(bus, message.RootWorkItemId, ex.Message).ConfigureAwait(false);
            return;
        }

        var workflowRunId = WorkItemInputDefaults.TryReadWorkflowRunId(
            ledger.Metadata,
            out var existingWorkflowRunId
        )
            ? existingWorkflowRunId
            : message.RootWorkItemId;

        var entryNode = WorkflowGraphNavigation.RequireWorkItemInput(snapshot);
        var workItemOutputs = entryNode.Outputs.ToDictionary(
            p => p.Id,
            p => concludedOutputs.TryGetValue(p.Id, out var v) ? v?.DeepClone() : null
        );

        var inlineChanged = false;
        var gateWaiting = false;
        try
        {
            (inlineChanged, gateWaiting) = await EvaluateInlineNodes(
                    snapshot,
                    concludedOutputs,
                    workItemOutputs,
                    inlineState,
                    gates,
                    bus,
                    message.RootWorkItemId
                )
                .ConfigureAwait(false);
        }
        catch (CommandValidationException ex)
        {
            await PersistInlineState(bus, message.RootWorkItemId, ledger, inlineState)
                .ConfigureAwait(false);
            await FailRoot(bus, message.RootWorkItemId, ex.Message).ConfigureAwait(false);
            return;
        }

        if (inlineChanged || gateWaiting || inlineState.WaitingGateIds.Count > 0)
        {
            await PersistInlineState(bus, message.RootWorkItemId, ledger, inlineState)
                .ConfigureAwait(false);
        }

        await GateSignals
            .Publish(
                bus,
                GateSignals.Diff(
                    message.RootWorkItemId,
                    snapshot,
                    waitingBefore,
                    inlineState.WaitingGateIds,
                    DateTimeOffset.UtcNow
                )
            )
            .ConfigureAwait(false);

        if (gateWaiting || inlineState.WaitingGateIds.Count > 0)
        {
            await advances
                .Schedule(
                    new AdvanceWorkflowExecution { RootWorkItemId = message.RootWorkItemId },
                    GatePollDelay
                )
                .ConfigureAwait(false);
            return;
        }

        if (inlineChanged)
        {
            // Re-read concluded outputs after retry/gate mutations (generation may have bumped).
            concludedOutputs = await BuildConcludedOutputs(
                    bus,
                    snapshot,
                    ledger,
                    executions,
                    inlineState
                )
                .ConfigureAwait(false);
        }

        var issuedNodeIds = IssuedNodeIdsForGeneration(executions, inlineState.Generation);

        var ready = WorkflowGraphNavigation.ReadyNodes(snapshot, issuedNodeIds, concludedOutputs);
        if (ready.Count > 0)
        {
            foreach (var next in ready)
            {
                var workspace = WorkItemInputDefaults.TryReadWorkspace(
                    ledger.Metadata,
                    out var sharedWorkspace
                )
                    ? sharedWorkspace
                    : workflowRunId.ToString("D");
                await DraftAndScheduleNode(
                        bus,
                        message.RootWorkItemId,
                        workflowRunId,
                        workspace,
                        snapshot,
                        next,
                        WorkflowGraphNavigation.BuildIssuedInputs(next, snapshot, concludedOutputs),
                        inlineState.Generation
                    )
                    .ConfigureAwait(false);
            }

            return;
        }

        var currentGenInFlight = executions
            .Where(e => WorkflowGraphNavigation.ReadGeneration(e.Ledger.Metadata) == inlineState.Generation)
            .ToList();
        if (HasInFlight(currentGenInFlight))
        {
            return;
        }

        var workerNodes = snapshot.Nodes.Where(InlineNodeDefaults.IsWorkerScheduled).ToList();
        var outputConnected = snapshot
            .Nodes.Where(WorkflowOutputDefaults.IsWorkflowOutput)
            .SelectMany(n => n.Inputs)
            .Any(p => snapshot.Connections.Any(c => c.InputPortId == p.Id));
        if (
            workerNodes.Count == 0
            && !snapshot.Nodes.Any(InlineNodeDefaults.IsInline)
            && !outputConnected
        )
        {
            var unnamed = snapshot
                .Nodes.Where(n =>
                    !WorkItemInputDefaults.IsWorkItemInput(n)
                    && !WorkflowOutputDefaults.IsWorkflowOutput(n)
                )
                .Select(n => string.IsNullOrWhiteSpace(n.Name) ? n.Id.ToString("D") : n.Name)
                .ToArray();
            var named =
                unnamed.Length == 0
                    ? $"Workflow '{snapshot.Name}' has no runnable node after the work-item input."
                    : $"Workflow '{snapshot.Name}' has no runnable node after the work-item input: {string.Join(", ", unnamed)}.";
            await FailRoot(bus, message.RootWorkItemId, named).ConfigureAwait(false);
            return;
        }

        // Untaken exclusive branches stay unissued with unsatisfied inbounds — that is success.
        var stuck = workerNodes
            .Where(n =>
                !issuedNodeIds.Contains(n.Id)
                && WorkflowGraphNavigation.InboundSatisfied(snapshot, n, concludedOutputs)
            )
            .Select(n => string.IsNullOrWhiteSpace(n.Name) ? n.Id.ToString("D") : n.Name)
            .ToArray();
        if (stuck.Length > 0)
        {
            await FailRoot(
                    bus,
                    message.RootWorkItemId,
                    $"Workflow '{snapshot.Name}' finished with unreachable nodes: {string.Join(", ", stuck)}."
                )
                .ConfigureAwait(false);
            return;
        }

        await RecordWorkflowOutput(bus, message.RootWorkItemId, snapshot, concludedOutputs)
            .ConfigureAwait(false);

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

    static async Task RecordWorkflowOutput(
        IOrchestraionBus bus,
        Guid rootWorkItemId,
        WorkflowSnapshot snapshot,
        Dictionary<Guid, JsonNode?> concludedOutputs
    )
    {
        var outputNode = snapshot.Nodes.FirstOrDefault(WorkflowOutputDefaults.IsWorkflowOutput);
        if (outputNode is null || outputNode.Inputs.Count == 0)
        {
            return;
        }

        var inputPortId = outputNode.Inputs[0].Id;
        var feeder = snapshot.Connections.FirstOrDefault(c => c.InputPortId == inputPortId);
        if (feeder is null || !concludedOutputs.TryGetValue(feeder.OutputPortId, out var value))
        {
            return;
        }

        var ledger = await bus.Request<GetWorkItemApi.Query, GetWorkItemApi.Response>(
                new GetWorkItemApi.Query { Id = rootWorkItemId }
            )
            .ConfigureAwait(false);
        var metadata = ledger.Metadata.DeepClone().AsObject();
        metadata[WorkflowOutputDefaults.MetadataWorkflowOutputKey] =
            WorkflowOutputDefaults.Envelope(value);
        await bus.Request<ReplaceWorkItemMetadataApi.Command, Unit>(
                new ReplaceWorkItemMetadataApi.Command
                {
                    Id = rootWorkItemId,
                    Metadata = metadata,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = "record workflow output",
                }
            )
            .ConfigureAwait(false);
    }

    static async Task FailRoot(IOrchestraionBus bus, Guid rootId, string reason)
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

    static async Task CancelRootIfExecuting(IOrchestraionBus bus, Guid rootId, string reason)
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
        IOrchestraionBus bus,
        Guid rootWorkItemId,
        Guid workflowRunId,
        string workspace,
        WorkflowSnapshot snapshot,
        WorkflowNode node,
        JsonObject issuedInputs,
        int generation
    )
    {
        await EnsureRelationshipType(bus).ConfigureAwait(false);

        var nodeWorkItemId = Guid.NewGuid();
        var data = WorkflowGraphNavigation.BuildNodeWorkItemData(node, issuedInputs);
        var metadata = new JsonObject
        {
            [WorkItemInputDefaults.MetadataWorkflowIdKey] = snapshot.Id.ToString("D"),
            [WorkItemInputDefaults.MetadataWorkflowRunIdKey] = workflowRunId.ToString("D"),
            [WorkItemInputDefaults.MetadataWorkspaceKey] = workspace,
            [WorkItemInputDefaults.MetadataRootWorkItemIdKey] = rootWorkItemId.ToString("D"),
            [WorkItemInputDefaults.MetadataNodeIdKey] = node.Id.ToString("D"),
            [WorkItemInputDefaults.MetadataNodeNameKey] = node.Name,
            [WorkItemInputDefaults.MetadataIssuedInputsKey] = issuedInputs.DeepClone(),
            [InlineNodeDefaults.MetadataGenerationKey] = generation,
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

    static async Task EnsureTracked(IOrchestraionBus bus, Guid workItemId, string reason)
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

    static async Task EnsureRelationshipType(IOrchestraionBus bus)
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
        IOrchestraionBus bus,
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
        IOrchestraionBus bus,
        WorkflowSnapshot snapshot,
        GetWorkItemApi.Response rootLedger,
        IReadOnlyList<NodeExecution> executions,
        InlineExecutionState inlineState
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

        foreach (var (portId, value) in inlineState.ConcludedPorts)
        {
            outputs[portId] = value?.DeepClone();
        }

        foreach (
            var execution in executions.Where(e =>
                e.Tracked.Status == TrackedWorkItemStatuses.Succeeded
                && WorkflowGraphNavigation.ReadGeneration(e.Ledger.Metadata)
                    == inlineState.Generation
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

    static HashSet<Guid> IssuedNodeIdsForGeneration(
        IReadOnlyList<NodeExecution> executions,
        int generation
    )
    {
        var issued = new HashSet<Guid>();
        foreach (var execution in executions)
        {
            if (WorkflowGraphNavigation.ReadGeneration(execution.Ledger.Metadata) != generation)
            {
                continue;
            }

            var raw = execution.Ledger.Metadata[WorkItemInputDefaults.MetadataNodeIdKey]
                ?.GetValue<string>();
            if (Guid.TryParse(raw, out var id))
            {
                issued.Add(id);
            }
        }

        return issued;
    }

    static async Task PersistInlineState(
        IOrchestraionBus bus,
        Guid rootWorkItemId,
        GetWorkItemApi.Response ledger,
        InlineExecutionState inlineState
    )
    {
        var metadata = ledger.Metadata.DeepClone().AsObject();
        metadata[InlineNodeDefaults.MetadataInlineStateKey] = inlineState.ToJson();
        await bus.Request<ReplaceWorkItemMetadataApi.Command, Unit>(
                new ReplaceWorkItemMetadataApi.Command
                {
                    Id = rootWorkItemId,
                    Metadata = metadata,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = "persist inline gate/retry execution state",
                }
            )
            .ConfigureAwait(false);
    }

    static async Task<(bool Changed, bool GateWaiting)> EvaluateInlineNodes(
        WorkflowSnapshot snapshot,
        Dictionary<Guid, JsonNode?> concludedOutputs,
        IReadOnlyDictionary<Guid, JsonNode?> workItemOutputs,
        InlineExecutionState inlineState,
        IGateScriptRunner gates,
        IOrchestraionBus bus,
        Guid rootWorkItemId
    )
    {
        var changed = false;
        var gateWaiting = false;
        var concludedInlineNodes = ConcludedInlineNodeIds(snapshot, inlineState);

        // Fixed-point: retry/gate conclusions can unblock further inline nodes in the same advance.
        for (var guard = 0; guard < snapshot.Nodes.Count + 2; guard++)
        {
            var ready = WorkflowGraphNavigation.ReadyInlineNodes(
                snapshot,
                concludedOutputs,
                concludedInlineNodes
            );
            if (ready.Count == 0)
            {
                break;
            }

            var progressed = false;
            foreach (var node in ready)
            {
                if (InlineNodeDefaults.IsRetry(node))
                {
                    var beforeGeneration = inlineState.Generation;
                    if (EvaluateRetry(snapshot, node, concludedOutputs, inlineState))
                    {
                        changed = true;
                        progressed = true;
                        if (inlineState.Generation != beforeGeneration)
                        {
                            RebuildConcludedAfterGenerationBump(
                                concludedOutputs,
                                workItemOutputs,
                                inlineState
                            );
                            concludedInlineNodes = ConcludedInlineNodeIds(snapshot, inlineState);
                        }
                        else
                        {
                            concludedInlineNodes.Add(node.Id);
                            foreach (var port in node.Outputs)
                            {
                                if (inlineState.ConcludedPorts.TryGetValue(port.Id, out var value))
                                {
                                    concludedOutputs[port.Id] = value?.DeepClone();
                                }
                            }
                        }
                    }

                    continue;
                }

                var (gateResult, arm) = await EvaluateGate(
                        snapshot,
                        node,
                        concludedOutputs,
                        inlineState,
                        gates,
                        rootWorkItemId
                    )
                    .ConfigureAwait(false);
                if (gateResult == GateEval.Waiting)
                {
                    gateWaiting = true;
                    progressed = true;
                    // Skip further eval this advance; the 1s poll re-checks waiting gates.
                    inlineState.WaitingGateIds.Add(node.Id);
                    concludedInlineNodes.Add(node.Id);
                    if (arm is not null)
                    {
                        await bus.Publish(
                                new ArmNodeWake
                                {
                                    WorkItemId = rootWorkItemId,
                                    NodeId = node.Id,
                                    Source = arm.Source,
                                    Match = arm.Match.DeepClone().AsObject(),
                                }
                            )
                            .ConfigureAwait(false);
                    }
                }
                else if (gateResult == GateEval.Ready)
                {
                    changed = true;
                    progressed = true;
                    concludedInlineNodes.Add(node.Id);
                    inlineState.WaitingGateIds.Remove(node.Id);
                    foreach (var port in node.Outputs)
                    {
                        if (inlineState.ConcludedPorts.TryGetValue(port.Id, out var value))
                        {
                            concludedOutputs[port.Id] = value?.DeepClone();
                        }
                    }

                    InvalidateRetriesFedByGate(
                        snapshot,
                        node,
                        concludedOutputs,
                        inlineState,
                        concludedInlineNodes
                    );
                }
            }

            if (!progressed)
            {
                break;
            }
        }

        return (changed, gateWaiting);
    }

    static void RebuildConcludedAfterGenerationBump(
        Dictionary<Guid, JsonNode?> concludedOutputs,
        IReadOnlyDictionary<Guid, JsonNode?> workItemOutputs,
        InlineExecutionState inlineState
    )
    {
        concludedOutputs.Clear();
        foreach (var (portId, value) in workItemOutputs)
        {
            concludedOutputs[portId] = value?.DeepClone();
        }

        foreach (var (portId, value) in inlineState.ConcludedPorts)
        {
            concludedOutputs[portId] = value?.DeepClone();
        }
    }

    static void InvalidateRetriesFedByGate(
        WorkflowSnapshot snapshot,
        WorkflowNode gate,
        Dictionary<Guid, JsonNode?> concludedOutputs,
        InlineExecutionState inlineState,
        HashSet<Guid> concludedInlineNodes
    )
    {
        var nodesByPort = WorkflowGraphNavigation.NodesByPortId(snapshot);
        foreach (var output in gate.Outputs)
        {
            if (!inlineState.ConcludedPorts.ContainsKey(output.Id))
            {
                continue;
            }

            foreach (
                var connection in snapshot.Connections.Where(c => c.OutputPortId == output.Id)
            )
            {
                if (!nodesByPort.TryGetValue(connection.InputPortId, out var target))
                {
                    continue;
                }

                if (!InlineNodeDefaults.IsRetry(target))
                {
                    continue;
                }

                var retryInput = target.Inputs.FirstOrDefault(p =>
                    p.Id == connection.InputPortId
                    && p.Name == InlineNodeDefaults.RetryRetryPortName
                );
                if (retryInput is null)
                {
                    continue;
                }

                foreach (var port in target.Outputs)
                {
                    inlineState.ConcludedPorts.Remove(port.Id);
                    concludedOutputs.Remove(port.Id);
                }

                concludedInlineNodes.Remove(target.Id);
            }
        }
    }

    static HashSet<Guid> ConcludedInlineNodeIds(
        WorkflowSnapshot snapshot,
        InlineExecutionState inlineState
    )
    {
        var ids = new HashSet<Guid>();
        foreach (var node in snapshot.Nodes.Where(InlineNodeDefaults.IsInline))
        {
            if (InlineNodeDefaults.IsGate(node) && inlineState.WaitingGateIds.Contains(node.Id))
            {
                // Waiting gates are re-evaluated each poll; do not treat as concluded.
                continue;
            }

            if (node.Outputs.Count > 0 && node.Outputs.All(p => inlineState.ConcludedPorts.ContainsKey(p.Id)))
            {
                ids.Add(node.Id);
                continue;
            }

            // Gate may conclude a subset of outputs (exclusive branch).
            if (
                InlineNodeDefaults.IsGate(node)
                && node.Outputs.Any(p => inlineState.ConcludedPorts.ContainsKey(p.Id))
            )
            {
                ids.Add(node.Id);
            }
        }

        return ids;
    }

    static bool EvaluateRetry(
        WorkflowSnapshot snapshot,
        WorkflowNode node,
        IReadOnlyDictionary<Guid, JsonNode?> concludedOutputs,
        InlineExecutionState inlineState
    )
    {
        var inputPort = node.Inputs.First(p => p.Name == InlineNodeDefaults.RetryInputPortName);
        var retryPort = node.Inputs.First(p => p.Name == InlineNodeDefaults.RetryRetryPortName);
        var outputPort = node.Outputs[0];

        var inputFeeder = snapshot.Connections.FirstOrDefault(c => c.InputPortId == inputPort.Id);
        var retryFeeder = snapshot.Connections.FirstOrDefault(c => c.InputPortId == retryPort.Id);

        JsonNode? retryValue = null;
        var hasRetry =
            retryFeeder is not null
            && concludedOutputs.TryGetValue(retryFeeder.OutputPortId, out retryValue);

        JsonNode? inputValue = null;
        var hasInput =
            inputFeeder is not null
            && concludedOutputs.TryGetValue(inputFeeder.OutputPortId, out inputValue);

        if (hasRetry)
        {
            var attempts = inlineState.RetryAttempts.GetValueOrDefault(node.Id) + 1;
            var maxRetries = InlineNodeDefaults.ReadMaxRetries(node);
            if (attempts > maxRetries)
            {
                throw new CommandValidationException(
                    $"Retry node '{node.Name}' exceeded maxRetries ({maxRetries})."
                );
            }

            inlineState.RetryAttempts[node.Id] = attempts;
            inlineState.BumpGeneration();

            // Drop prior inline conclusions so the new generation re-runs gates/downstream.
            var stalePorts = snapshot
                .Nodes.Where(InlineNodeDefaults.IsInline)
                .SelectMany(n => n.Outputs.Select(p => p.Id))
                .ToList();
            inlineState.ClearConcludedPorts(stalePorts);
            inlineState.WaitingGateIds.Clear();

            // Keep the rework feeder conclusion available only long enough to coalesce;
            // the retry output is the value for this generation.
            inlineState.SetConcluded(outputPort.Id, retryValue);
            return true;
        }

        if (!hasInput)
        {
            return false;
        }

        if (inlineState.ConcludedPorts.ContainsKey(outputPort.Id))
        {
            return false;
        }

        inlineState.SetConcluded(outputPort.Id, inputValue);
        return true;
    }

    static async Task<(GateEval Result, GateWakeArm? Arm)> EvaluateGate(
        WorkflowSnapshot snapshot,
        WorkflowNode node,
        IReadOnlyDictionary<Guid, JsonNode?> concludedOutputs,
        InlineExecutionState inlineState,
        IGateScriptRunner gates,
        Guid rootWorkItemId
    )
    {
        if (node.Outputs.Any(p => inlineState.ConcludedPorts.ContainsKey(p.Id)))
        {
            return (GateEval.Ready, null);
        }

        var body = InlineNodeDefaults.ReadGateBody(node);
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new CommandValidationException($"Gate node '{node.Name}' is missing a body.");
        }

        var issued = WorkflowGraphNavigation.BuildIssuedInputs(node, snapshot, concludedOutputs);
        var inputsByName = new JsonObject();
        foreach (var property in issued)
        {
            if (property.Value is not JsonObject entry)
            {
                continue;
            }

            var portName = entry["portName"]?.GetValue<string>() ?? property.Key;
            inputsByName[portName] = entry["value"]?.DeepClone();
        }

        var result = await gates.Run(body, inputsByName, rootWorkItemId, node.Id).ConfigureAwait(false);
        if (result.Error is not null)
        {
            throw new CommandValidationException($"Gate node '{node.Name}' failed: {result.Error}");
        }

        if (!result.Ready)
        {
            inlineState.WaitingGateIds.Add(node.Id);
            return (GateEval.Waiting, result.Arm);
        }

        inlineState.WaitingGateIds.Remove(node.Id);

        // Pass-through defaults: any input name that matches an output port name.
        var passThrough = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);
        foreach (var property in inputsByName)
        {
            passThrough[property.Key] = property.Value?.DeepClone();
        }

        if (result.Outputs is not null)
        {
            foreach (var property in result.Outputs)
            {
                passThrough[property.Key] = property.Value?.DeepClone();
            }
        }

        var anySet = false;
        foreach (var port in node.Outputs)
        {
            if (!passThrough.TryGetValue(port.Name, out var value))
            {
                continue;
            }

            inlineState.SetConcluded(port.Id, value);
            anySet = true;
        }

        if (!anySet && node.Outputs.Count == 1 && result.Outputs is null)
        {
            // Single-output gate with no explicit outputs: pass the whole inputs object.
            inlineState.SetConcluded(node.Outputs[0].Id, inputsByName.DeepClone());
            anySet = true;
        }

        if (!anySet)
        {
            throw new CommandValidationException(
                $"Gate node '{node.Name}' returned ready without setting any declared output ports."
            );
        }

        return (GateEval.Ready, null);
    }

    enum GateEval
    {
        Ready,
        Waiting,
    }

    sealed record NodeExecution(
        GetWorkItemApi.Response Ledger,
        GetTrackedWorkItemApi.Response Tracked
    );
}
