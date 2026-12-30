using Orchestraion.Configuration;
using Orchestraion.DelegateWorkflow.Projections;
using JasperFx.Events.Projections;
using Marten;

namespace Orchestraion;

public static class MartenConfiguration
{
    public static void Configure(StoreOptions opts)
    {
        opts.DatabaseSchemaName = "delegate_workflows";
        opts.ApplyChangesLockId = MartenApplyChangesLock.ForSchema(opts.DatabaseSchemaName);

        opts.Projections.Add<DelegateWorkflowView>(ProjectionLifecycle.Inline);
        opts.Projections.Add<DelegateWorkflowIndex>(ProjectionLifecycle.Inline);
        opts.Projections.Add<DelegateWorkflowVersionView>(ProjectionLifecycle.Inline);

        opts.Schema.For<DelegateWorkflowIndex.Model>().Identity(x => x.Id);
        opts.Schema.For<DelegateWorkflowVersionView.Model>().Identity(x => x.Id);
    }
}
