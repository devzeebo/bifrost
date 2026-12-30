using System.Text.Json;
using System.Text.Json.Nodes;
using Orchestraion.DelegateWorkflow.Content;
using Orchestraion.DelegateWorkflow.ValueObjects;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.TypeSchema;
using Orchestraion.Wake.Contracts;
using Orchestraion.Workflows.Contracts;
using Orchestraion.WorkItems.Contracts;
using Marten;
using Microsoft.Extensions.Options;

namespace Orchestraion.DelegateWorkflow.Execution;

/// <summary>
/// Advances a delegate run one transition at a time. All run state is read from and written to the
/// delegate root work item (<c>metadata.delegateExecutionState</c>); this handler keeps nothing between
/// messages. A node with one outgoing connection advances directly; two or more ask the router.
/// A gate re-runs its script every <c>pollIntervalSeconds</c> (default <see cref="GatePollInterval"/>)
/// until it reports ready; it may then force the next target or narrow the router's choices
/// (<see cref="DelegateExecutionState.NextRoute"/>).
/// </summary>
public static class AdvanceDelegateWorkflowExecutionHandler
{
    public static readonly TimeSpan GatePollInterval = TimeSpan.FromSeconds(
        DelegateNodeDefaults.DefaultGatePollIntervalSeconds
    );

    public static async Task Handle(
        AdvanceDelegateWorkflowExecution message,
        IQuerySession session,
        DelegateWorkflowResolver resolver,
        IOrchestraionBus bus,
        INodeTransformerRunner transformers,
        IDelegateWorkflowRouter router,
        ISubWorkflowCatalog catalog,
        IDelegateGateScriptRunner gates,
        IDelegateAdvanceScheduler scheduler,
        IOptions<DelegateExecutionOptions> options
    )
    {
        var rootId = message.RootWorkItemId;
        var root = await bus.TryGetTracked(rootId);
        if (root is null || DelegateRootLifecycle.IsTerminal(root.Status))
        {
            return;
        }

        var ledger = await bus.TryGetLedger(rootId);
        if (ledger is null)
        {
            await bus.FailRoot(rootId, $"Delegate work item {rootId} was not found on the ledger.");
            return;
        }

        var snapshot = DelegateWorkflowSnapshot.TryRead(ledger.Metadata);
        if (snapshot is null)
        {
            ledger = await Start(rootId, ledger, session, resolver, bus);
            if (ledger is null)
            {
                return;
            }

            snapshot = DelegateWorkflowSnapshot.TryRead(ledger.Metadata)!;
        }

        if (root.Status == TrackedWorkItemStatuses.Pending)
        {
            await bus.BeginExecuting(rootId);
        }

        var state =
            DelegateExecutionState.TryRead(ledger.Metadata)
            ?? throw new InvalidOperationException($"Delegate work item {rootId} has no execution state.");

        if (state.ActiveKind == DelegateExecutionState.Kinds.Gate && state.ActiveNodeId is not null)
        {
            var opened = await EvaluateGate(rootId, snapshot, state, bus, gates, scheduler);
            if (opened is null)
            {
                return;
            }

            await bus.Publish(
                new WorkItemGateCleared { WorkItemId = rootId, GateNodeId = state.ActiveNodeId.Value }
            );
            state = opened;
            ledger = await Persist(bus, rootId, state, $"open gate at step {state.Steps.Count - 1}");
        }
        else if (state.ActiveSubWorkItemId is { } subId)
        {
            var concluded = await ConcludeActive(rootId, subId, snapshot, state, bus, transformers);
            if (concluded is null)
            {
                return;
            }

            state = concluded;
            ledger = await Persist(bus, rootId, state, $"conclude step {state.Steps.Count - 1}");
        }

        await Transition(
            rootId,
            ledger,
            snapshot,
            state,
            bus,
            transformers,
            router,
            catalog,
            gates,
            scheduler,
            options.Value.MaxSteps
        );
    }

    static async Task<GetWorkItemApi.Response?> Start(
        Guid rootId,
        GetWorkItemApi.Response ledger,
        IQuerySession session,
        DelegateWorkflowResolver resolver,
        IOrchestraionBus bus
    )
    {
        if (!DelegateWorkItemDefaults.TryReadDelegateWorkflowId(ledger.Metadata, out var delegateWorkflowId))
        {
            return null;
        }

        DelegateWorkflowSnapshot snapshot;
        try
        {
            snapshot = DelegateWorkflowSnapshot.FromResolved(
                await resolver.ResolvePublished(session, delegateWorkflowId)
            );
        }
        catch (Exception ex) when (ex is NotFoundException or CommandValidationException)
        {
            await bus.FailRoot(rootId, ex.Message);
            return null;
        }

        var inputSchema = DelegateNodeDefaults.ReadInputSchema(snapshot.Entry) ?? DelegateNodeDefaults.DefaultInputSchema;
        if (!TypeSchemaInstance.TryEvaluate(ledger.Data, inputSchema, RepositoryForm.Id, out var detail))
        {
            await bus.FailRoot(
                rootId,
                $"Work item data does not satisfy delegate workflow '{snapshot.Name}' input type: {detail}"
            );
            return null;
        }

        var workItem = new JsonObject { ["data"] = ledger.Data.DeepClone() };
        if (DelegateWorkItemDefaults.TryReadWorkspace(ledger.Metadata, out var workspace))
        {
            workItem["workspace"] = workspace;
        }

        var metadata = ledger.Metadata.DeepClone().AsObject();
        metadata[DelegateWorkItemDefaults.MetadataDelegateWorkflowSnapshotKey] = snapshot.ToJson();
        metadata[DelegateWorkItemDefaults.MetadataDelegateWorkflowVersionKey] = snapshot.Version;
        metadata[DelegateWorkItemDefaults.MetadataDelegateExecutionStateKey] = new DelegateExecutionState
        {
            CurrentNodeId = snapshot.Entry.Id,
            CurrentValue = workItem,
        }.ToJson();
        await bus.ReplaceMetadata(rootId, metadata, "snapshot delegate workflow shape at start");
        await bus.Publish(
            new WorkItemDescribed
            {
                WorkItemId = rootId,
                Title = snapshot.Name,
                Subtitle = WorkItemDescribed.SubtitleFrom(ledger.Data),
            }
        );
        return await bus.TryGetLedger(rootId);
    }

    /// <summary>Folds a finished sub-workflow run into the state; null while it is still running or after ending the root.</summary>
    static async Task<DelegateExecutionState?> ConcludeActive(
        Guid rootId,
        Guid subId,
        DelegateWorkflowSnapshot snapshot,
        DelegateExecutionState state,
        IOrchestraionBus bus,
        INodeTransformerRunner transformers
    )
    {
        var node = snapshot.NodeById(state.ActiveNodeId!.Value);
        var sub = await bus.TryGetTracked(subId);
        if (sub is null)
        {
            if (await bus.TryGetLedger(subId) is null && state.ActiveWorkItem is JsonObject workItem)
            {
                await ScheduleSubWorkflow(rootId, subId, node, workItem, bus);
            }

            return null;
        }

        if (sub.Status == TrackedWorkItemStatuses.Failed)
        {
            await bus.FailRoot(rootId, $"Sub-workflow for node '{node.Name}' ({subId}) failed.");
            return null;
        }

        if (sub.Status == TrackedWorkItemStatuses.Canceled)
        {
            await bus.CancelRootIfExecuting(
                rootId,
                WorkItemLifecycleActors.Orchestrator,
                $"Sub-workflow for node '{node.Name}' ({subId}) was canceled."
            );
            return null;
        }

        if (sub.Status != TrackedWorkItemStatuses.Succeeded)
        {
            return null;
        }

        var subLedger = await bus.TryGetLedger(subId);
        WorkflowOutputDefaults.TryReadWorkflowOutput(subLedger?.Metadata, out var output);
        var port = node.Inputs.FirstOrDefault(p => p.Id == state.TriggeringPortId);
        var value = output;
        if (DelegateNodeDefaults.ReadOutputTransformer(node) is { } body)
        {
            WorkItemInputDefaults.TryReadWorkspace(subLedger?.Metadata, out var workspace);
            var result = await transformers.RunOutputTransformer(
                body,
                output,
                state.ActiveInput,
                port?.Name ?? "",
                workspace.Length == 0 ? null : workspace
            );
            if (!result.Succeeded)
            {
                await bus.FailRoot(rootId, $"Node '{node.Name}' {result.Error}");
                return null;
            }

            value = result.Value;
            var outSchema = node.Outputs[0].Schema;
            if (!TypeSchemaInstance.TryEvaluate(value, outSchema, RepositoryForm.Either, out var detail))
            {
                await bus.FailRoot(
                    rootId,
                    $"Node '{node.Name}' output transformer result does not satisfy its output type: {detail}"
                );
                return null;
            }
        }

        var step = new DelegateExecutionState.Step
        {
            Index = state.Steps.Count,
            NodeId = node.Id,
            NodeName = node.Name,
            Kind = DelegateExecutionState.Kinds.Workflow,
            WorkflowId = DelegateNodeDefaults.ReadWorkflowId(node),
            TriggeringPortId = state.TriggeringPortId,
            SubWorkItemId = subId,
            Input = state.ActiveInput?.DeepClone(),
            Output = value?.DeepClone(),
            Decision = state.ActiveDecision,
        };
        return Completed(state, node, value, step);
    }

    /// <summary>
    /// Runs the active gate's script; null while it waits (an advance is rescheduled) or after failing the root.
    /// <paramref name="entering"/> marks the first evaluation, which announces the stop when the gate waits.
    /// </summary>
    static async Task<DelegateExecutionState?> EvaluateGate(
        Guid rootId,
        DelegateWorkflowSnapshot snapshot,
        DelegateExecutionState state,
        IOrchestraionBus bus,
        IDelegateGateScriptRunner gates,
        IDelegateAdvanceScheduler scheduler,
        bool entering = false
    )
    {
        var node = snapshot.NodeById(state.ActiveNodeId!.Value);
        var port = node.Inputs.FirstOrDefault(p => p.Id == state.TriggeringPortId);
        var inputs = new JsonObject
        {
            [port?.Name ?? DelegateNodeDefaults.InputPortBaseName] = state.ActiveInput?.DeepClone(),
        };
        var result = await gates.Run(DelegateNodeDefaults.ReadGateBody(node) ?? "", inputs, rootId, node.Id);
        if (!result.Succeeded)
        {
            await bus.FailRoot(rootId, $"Node '{node.Name}' {result.Error}");
            return null;
        }

        if (!result.Ready)
        {
            if (result.Arm is { } arm)
            {
                await bus.Publish(
                    new ArmNodeWake
                    {
                        WorkItemId = rootId,
                        NodeId = node.Id,
                        Source = arm.Source,
                        Match = arm.Match.DeepClone().AsObject(),
                    }
                );
            }

            if (entering)
            {
                await bus.Publish(
                    new WorkItemStoppedAtGate
                    {
                        WorkItemId = rootId,
                        GateNodeId = node.Id,
                        GateName = node.Name,
                        StoppedAt = DateTimeOffset.UtcNow,
                    }
                );
            }

            await scheduler.Schedule(
                new AdvanceDelegateWorkflowExecution { RootWorkItemId = rootId },
                DelegateNodeDefaults.ReadGatePollInterval(node)
            );
            return null;
        }

        var outPort = node.Outputs[0];
        var value = state.ActiveInput?.DeepClone();
        if (result.Outputs is { } outputs && outputs.TryGetPropertyValue(outPort.Name, out var set))
        {
            value = set?.DeepClone();
            if (!TypeSchemaInstance.TryEvaluate(value, outPort.Schema, RepositoryForm.Either, out var detail))
            {
                await bus.FailRoot(
                    rootId,
                    $"Node '{node.Name}' gate output '{outPort.Name}' does not satisfy its output type: {detail}"
                );
                return null;
            }
        }

        DelegateExecutionState.PendingRoute? route = null;
        if (result.Navigate is { } navigate)
        {
            var outgoing = snapshot.Outgoing(node);
            var references = navigate == DelegateGateResult.DecideNavigation ? result.Allowed ?? [] : [navigate];
            var targets = new List<Guid>();
            foreach (var reference in references)
            {
                var (target, problem) = ResolveTarget(outgoing, reference);
                if (target is null)
                {
                    await bus.FailRoot(rootId, $"Node '{node.Name}' gate navigation {problem}");
                    return null;
                }

                if (!targets.Contains(target.Id))
                {
                    targets.Add(target.Id);
                }
            }

            route = navigate == DelegateGateResult.DecideNavigation
                ? new DelegateExecutionState.PendingRoute { AllowedNodeIds = targets }
                : new DelegateExecutionState.PendingRoute { ForcedNodeId = targets[0] };
        }

        var step = new DelegateExecutionState.Step
        {
            Index = state.Steps.Count,
            NodeId = node.Id,
            NodeName = node.Name,
            Kind = DelegateExecutionState.Kinds.Gate,
            TriggeringPortId = state.TriggeringPortId,
            Input = state.ActiveInput?.DeepClone(),
            Output = value?.DeepClone(),
            Decision = state.ActiveDecision,
        };
        return Completed(state, node, value, step) with { NextRoute = route };
    }

    /// <summary>Matches a gate reference to an outgoing target by node id, then by case-insensitive name.</summary>
    static (DelegateWorkflowNode? Target, string? Problem) ResolveTarget(
        IReadOnlyList<(DelegateWorkflowConnection Connection, DelegateWorkflowNode Target, DelegateWorkflowPort Port)> outgoing,
        string reference
    )
    {
        var targets = outgoing.Select(o => o.Target).DistinctBy(t => t.Id).ToList();
        if (Guid.TryParse(reference, out var id) && targets.FirstOrDefault(t => t.Id == id) is { } byId)
        {
            return (byId, null);
        }

        var byName = targets
            .Where(t => string.Equals(t.Name.Trim(), reference.Trim(), StringComparison.OrdinalIgnoreCase))
            .ToList();
        return byName.Count switch
        {
            1 => (byName[0], null),
            0 => (
                null,
                $"'{reference}' is not a connected target; expected one of {string.Join(", ", targets.Select(t => $"'{t.Name}'"))}."
            ),
            _ => (null, $"'{reference}' matches more than one connected target; use a node id."),
        };
    }

    static DelegateExecutionState Completed(
        DelegateExecutionState state,
        DelegateWorkflowNode node,
        JsonNode? value,
        DelegateExecutionState.Step step
    ) =>
        state with
        {
            CurrentNodeId = node.Id,
            CurrentValue = value,
            ActiveNodeId = null,
            ActiveKind = null,
            TriggeringPortId = null,
            ActiveSubWorkItemId = null,
            ActiveInput = null,
            ActiveWorkItem = null,
            ActiveDecision = null,
            NextRoute = null,
            Steps = [.. state.Steps, step],
        };

    static async Task Transition(
        Guid rootId,
        GetWorkItemApi.Response ledger,
        DelegateWorkflowSnapshot snapshot,
        DelegateExecutionState state,
        IOrchestraionBus bus,
        INodeTransformerRunner transformers,
        IDelegateWorkflowRouter router,
        ISubWorkflowCatalog catalog,
        IDelegateGateScriptRunner gates,
        IDelegateAdvanceScheduler scheduler,
        int maxSteps
    )
    {
        var current = snapshot.NodeById(state.CurrentNodeId);
        var outgoing = snapshot.Outgoing(current);
        if (outgoing.Count == 0)
        {
            await bus.FailRoot(rootId, $"Node '{current.Name}' has no outgoing connection; nothing to run next.");
            return;
        }

        var route = state.NextRoute;
        state = state with { NextRoute = null };
        if (route?.ForcedNodeId is { } forcedId)
        {
            outgoing = [.. outgoing.Where(o => o.Target.Id == forcedId)];
        }
        else if (route?.AllowedNodeIds is { } allowedIds)
        {
            outgoing = [.. outgoing.Where(o => allowedIds.Contains(o.Target.Id))];
        }

        if (outgoing.Count == 0)
        {
            await bus.FailRoot(rootId, $"Gate '{current.Name}' navigated to a node that is no longer connected.");
            return;
        }

        DelegateExecutionState.Decision? decision = null;
        var next = outgoing[0];
        if (route is not null && outgoing.Count == 1)
        {
            decision = new DelegateExecutionState.Decision
            {
                Workflow = DelegateNodeDefaults.CandidateKey(next.Target),
                Reasoning = $"Gate '{current.Name}' navigated to '{next.Target.Name}'.",
                Forced = true,
            };
        }
        else if (outgoing.Count > 1)
        {
            var candidates = outgoing.Select(o => Candidate(o.Target)).ToList();
            try
            {
                decision = await router.SelectNext(
                    new RoutingRequest
                    {
                        RootWorkItemId = rootId,
                        DelegateWorkflowName = snapshot.Name,
                        Candidates = candidates,
                        CurrentValue = state.CurrentValue,
                        InitialData = ledger.Data,
                        Steps = state.Steps,
                    }
                );
            }
            catch (RoutingException ex)
            {
                await bus.FailRoot(rootId, $"Could not route from node '{current.Name}': {ex.Message}");
                return;
            }

            var chosen = candidates.FindIndex(c => c.Key == decision.Workflow);
            if (chosen < 0)
            {
                await bus.FailRoot(
                    rootId,
                    $"Could not route from node '{current.Name}': '{decision.Workflow}' is not a candidate."
                );
                return;
            }

            next = outgoing[chosen];
        }

        if (DelegateNodeDefaults.IsOutput(next.Target))
        {
            await Finish(rootId, ledger, state, next.Target, next.Port, decision, bus);
            return;
        }

        if (state.Steps.Count >= maxSteps)
        {
            await bus.FailRoot(
                rootId,
                $"Delegate workflow '{snapshot.Name}' reached the limit of {maxSteps} steps without finishing."
            );
            return;
        }

        if (DelegateNodeDefaults.IsGate(next.Target))
        {
            var waiting = state with
            {
                ActiveNodeId = next.Target.Id,
                ActiveKind = DelegateExecutionState.Kinds.Gate,
                TriggeringPortId = next.Port.Id,
                ActiveSubWorkItemId = null,
                ActiveInput = state.CurrentValue?.DeepClone(),
                ActiveWorkItem = null,
                ActiveDecision = decision,
            };
            await Persist(bus, rootId, waiting, $"wait at gate '{next.Target.Name}'");
            await PublishProgressed(bus, rootId, state, next.Target);
            var opened = await EvaluateGate(rootId, snapshot, waiting, bus, gates, scheduler, entering: true);
            if (opened is null)
            {
                return;
            }

            var openedLedger = await Persist(bus, rootId, opened, $"open gate at step {opened.Steps.Count - 1}");
            await Transition(
                rootId,
                openedLedger,
                snapshot,
                opened,
                bus,
                transformers,
                router,
                catalog,
                gates,
                scheduler,
                maxSteps
            );
            return;
        }

        var workItem = state.CurrentValue;
        if (DelegateNodeDefaults.ReadInputTransformer(next.Target, next.Port.Id) is { } body)
        {
            var result = await transformers.RunInputTransformer(body, state.CurrentValue, next.Port.Name);
            if (!result.Succeeded)
            {
                await bus.FailRoot(rootId, $"Node '{next.Target.Name}' {result.Error}");
                return;
            }

            workItem = result.Value;
        }

        var workflowId = DelegateNodeDefaults.ReadWorkflowId(next.Target)!.Value;
        if (await CheckWorkItem(workItem, workflowId, catalog) is { } problem)
        {
            await bus.FailRoot(rootId, $"Node '{next.Target.Name}' cannot start its workflow: {problem}");
            return;
        }

        var subId = Guid.NewGuid();
        var scheduled = state with
        {
            ActiveNodeId = next.Target.Id,
            ActiveKind = DelegateExecutionState.Kinds.Workflow,
            TriggeringPortId = next.Port.Id,
            ActiveSubWorkItemId = subId,
            ActiveInput = state.CurrentValue?.DeepClone(),
            ActiveWorkItem = workItem!.DeepClone(),
            ActiveDecision = decision,
        };
        await Persist(bus, rootId, scheduled, $"schedule node '{next.Target.Name}'");
        await PublishProgressed(bus, rootId, state, next.Target);
        await ScheduleSubWorkflow(rootId, subId, next.Target, workItem.AsObject(), bus);
    }

    static Task PublishProgressed(
        IOrchestraionBus bus,
        Guid rootId,
        DelegateExecutionState state,
        DelegateWorkflowNode node
    ) =>
        bus.Publish(
            new WorkItemProgressed
            {
                WorkItemId = rootId,
                StepIndex = state.Steps.Count,
                StepName = node.Name,
            }
        );

    static RoutingCandidate Candidate(DelegateWorkflowNode target) =>
        new(
            DelegateNodeDefaults.CandidateKey(target),
            target.Name,
            DelegateNodeDefaults.IsOutput(target)
                ? "Finish the delegate workflow with the current state as its output."
                : DelegateNodeDefaults.ReadDescription(target)
                    ?? (DelegateNodeDefaults.IsGate(target) ? "Wait at this gate before continuing." : null)
        );

    static async Task<string?> CheckWorkItem(JsonNode? workItem, Guid workflowId, ISubWorkflowCatalog catalog)
    {
        if (workItem is not JsonObject obj || !obj.ContainsKey("data"))
        {
            return "the work item must be an object with 'data' (and optional 'workspace').";
        }

        if (obj["workspace"] is { } workspace && workspace.GetValueKind() is not (JsonValueKind.String or JsonValueKind.Null))
        {
            return "'workspace' must be a string when present.";
        }

        var shapes = await catalog.Load([workflowId]);
        if (!shapes.TryGetValue(workflowId, out var shape))
        {
            return $"workflow {workflowId} does not exist.";
        }

        return TypeSchemaInstance.TryEvaluate(obj["data"], shape.InputSchema, RepositoryForm.Id, out var detail)
            ? null
            : $"data does not satisfy workflow '{shape.Name}' input type: {detail}";
    }

    static async Task ScheduleSubWorkflow(
        Guid rootId,
        Guid subId,
        DelegateWorkflowNode node,
        JsonObject workItem,
        IOrchestraionBus bus
    )
    {
        var workspace = workItem["workspace"] is JsonValue w && w.GetValueKind() == JsonValueKind.String
            ? w.GetValue<string>()
            : null;
        try
        {
            await bus.Request<CreateAttachedWorkItemApi.Command, Unit>(
                new CreateAttachedWorkItemApi.Command
                {
                    WorkItemId = subId,
                    WorkflowId = DelegateNodeDefaults.ReadWorkflowId(node)!.Value,
                    Data = workItem["data"]?.DeepClone() ?? JsonValue.Create((string?)null)!,
                    Workspace = workspace,
                    ParentWorkItemId = rootId,
                    Status = TrackedWorkItemStatuses.Pending,
                    Actor = WorkItemLifecycleActors.Orchestrator,
                    Reason = $"delegate node '{node.Name}'",
                }
            );
        }
        catch (BusException ex) when (ex.Error.Code is BusErrorCodes.Validation or BusErrorCodes.NotFound)
        {
            await bus.FailRoot(rootId, $"Node '{node.Name}' could not start its workflow: {ex.Error.Message}");
        }
        catch (Orchestraion.Workflows.Contracts.ContractValidationException ex)
        {
            await bus.FailRoot(rootId, $"Node '{node.Name}' could not start its workflow: {ex.Message}");
        }
    }

    static async Task Finish(
        Guid rootId,
        GetWorkItemApi.Response ledger,
        DelegateExecutionState state,
        DelegateWorkflowNode output,
        DelegateWorkflowPort port,
        DelegateExecutionState.Decision? decision,
        IOrchestraionBus bus
    )
    {
        var metadata = ledger.Metadata.DeepClone().AsObject();
        var finalState = state with
        {
            CurrentNodeId = output.Id,
            Steps =
            [
                .. state.Steps,
                new DelegateExecutionState.Step
                {
                    Index = state.Steps.Count,
                    NodeId = output.Id,
                    NodeName = output.Name,
                    TriggeringPortId = port.Id,
                    Input = state.CurrentValue?.DeepClone(),
                    Output = state.CurrentValue?.DeepClone(),
                    Decision = decision,
                },
            ],
        };
        metadata[DelegateWorkItemDefaults.MetadataDelegateExecutionStateKey] = finalState.ToJson();
        metadata[DelegateWorkItemDefaults.MetadataWorkflowOutputKey] = WorkflowOutputDefaults.Envelope(state.CurrentValue);
        await bus.ReplaceMetadata(rootId, metadata, "record delegate workflow output");
        await bus.SucceedRoot(rootId, "delegate workflow reached its output");
    }

    static async Task<GetWorkItemApi.Response> Persist(
        IOrchestraionBus bus,
        Guid rootId,
        DelegateExecutionState state,
        string reason
    )
    {
        var ledger = await bus.TryGetLedger(rootId)
            ?? throw new InvalidOperationException($"Delegate work item {rootId} disappeared.");
        var metadata = ledger.Metadata.DeepClone().AsObject();
        metadata[DelegateWorkItemDefaults.MetadataDelegateExecutionStateKey] = state.ToJson();
        await bus.ReplaceMetadata(rootId, metadata, reason);
        return ledger with { Metadata = metadata };
    }
}
