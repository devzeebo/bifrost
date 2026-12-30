using Orchestraion.Configuration;
using Orchestraion.Workflows.Projections;
using JasperFx.Events.Projections;
using Marten;

namespace Orchestraion;

public static class MartenConfiguration
{
    public static void Configure(StoreOptions opts)
    {
        opts.DatabaseSchemaName = "workflows";
        opts.ApplyChangesLockId = MartenApplyChangesLock.ForSchema(opts.DatabaseSchemaName);

        opts.Projections.Add<WorkflowView>(ProjectionLifecycle.Inline);
        opts.Projections.Add<WorkflowIndex>(ProjectionLifecycle.Inline);
        opts.Projections.Add<WorkflowVersionView>(ProjectionLifecycle.Inline);

        opts.Schema.For<WorkflowIndex.Model>().Identity(x => x.Id);
        opts.Schema.For<WorkflowVersionView.Model>().Identity(x => x.Id);
    }
}
