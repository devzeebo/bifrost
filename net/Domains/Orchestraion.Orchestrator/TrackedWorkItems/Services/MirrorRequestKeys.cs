using Orchestraion.Orchestrator.Contracts;

namespace Orchestraion.TrackedWorkItems.Services;

public static class MirrorRequestKeys
{
    public static string ForCreate(Guid id, string status) =>
        $"{id:D}:create:{TrackedWorkItemStatuses.Normalize(status)}";

    public static string For(
        Guid id,
        WorkItemLifecycleAction action,
        string fromStatus
    ) =>
        $"{id:D}:{action.ToString().ToLowerInvariant()}:{TrackedWorkItemStatuses.Normalize(fromStatus)}";

    public static string For(
        Guid id,
        WorkItemLifecycleAction action,
        string fromStatus,
        Guid runId
    ) =>
        $"{id:D}:{action.ToString().ToLowerInvariant()}:{TrackedWorkItemStatuses.Normalize(fromStatus)}:{runId:D}";

    public static string For(
        Guid id,
        WorkItemLifecycleAction action,
        string fromStatus,
        Guid runId,
        int holdCycle
    ) =>
        $"{id:D}:{action.ToString().ToLowerInvariant()}:{TrackedWorkItemStatuses.Normalize(fromStatus)}:{runId:D}:hold-{holdCycle}";

    public static string For(
        Guid id,
        WorkItemLifecycleAction action,
        string fromStatus,
        int holdCycle
    ) =>
        $"{id:D}:{action.ToString().ToLowerInvariant()}:{TrackedWorkItemStatuses.Normalize(fromStatus)}:hold-{holdCycle}";
}
