using Orchestraion.Configuration;
using Orchestraion.Runs.Projections;
using Orchestraion.TrackedWorkItems.Projections;
using Orchestraion.WorkerNodes.Projections;
using JasperFx.Events.Projections;
using Marten;

namespace Orchestraion;

public static class MartenConfiguration
{
    public static void Configure(StoreOptions opts)
    {
        opts.DatabaseSchemaName = "orchestrator";
        opts.ApplyChangesLockId = MartenApplyChangesLock.ForSchema(opts.DatabaseSchemaName);
        opts.Projections.Add<WorkerNodeView>(ProjectionLifecycle.Inline);
        opts.Projections.Add<RunView>(ProjectionLifecycle.Inline);
        opts.Projections.Add<TrackedWorkItemView>(ProjectionLifecycle.Inline);
    }
}

