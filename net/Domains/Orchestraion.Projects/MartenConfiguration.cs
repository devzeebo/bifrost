using Orchestraion.Configuration;
using Orchestraion.Projects.Projections;
using Orchestraion.Repositories.Projections;
using JasperFx.Events.Projections;
using Marten;

namespace Orchestraion;

public static class MartenConfiguration
{
    public static void Configure(StoreOptions opts)
    {
        opts.DatabaseSchemaName = "projects";
        opts.ApplyChangesLockId = MartenApplyChangesLock.ForSchema(opts.DatabaseSchemaName);

        opts.Projections.Add<ProjectView>(ProjectionLifecycle.Inline);
        opts.Projections.Add<ProjectIndex>(ProjectionLifecycle.Inline);
        opts.Projections.Add<RepositoryView>(ProjectionLifecycle.Inline);
        opts.Projections.Add<RepositoryIndex>(ProjectionLifecycle.Inline);
        opts.Projections.Add<RepositoryByUrl>(ProjectionLifecycle.Inline);
        opts.Projections.Add<RepositoryProjects>(ProjectionLifecycle.Inline);

        opts.Schema.For<ProjectIndex.Model>().Identity(x => x.Id);
        opts.Schema.For<RepositoryIndex.Model>().Identity(x => x.Id);
    }
}
