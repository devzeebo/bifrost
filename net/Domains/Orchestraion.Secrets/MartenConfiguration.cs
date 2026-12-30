using Orchestraion.Configuration;
using Orchestraion.Secrets.Documents;
using Orchestraion.Secrets.Projections;
using JasperFx.Events.Projections;
using Marten;

namespace Orchestraion;

public static class MartenConfiguration
{
    public static void Configure(StoreOptions opts)
    {
        opts.DatabaseSchemaName = "secrets";
        opts.ApplyChangesLockId = MartenApplyChangesLock.ForSchema(opts.DatabaseSchemaName);

        opts.Projections.Add<SecretView>(ProjectionLifecycle.Inline);
        opts.Projections.Add<SecretIndex>(ProjectionLifecycle.Inline);
        opts.Projections.Add<SecretByName>(ProjectionLifecycle.Inline);

        opts.Schema.For<SecretIndex.Model>().Identity(x => x.Id);
        opts.Schema.For<SecretByName.Model>().Identity(x => x.Id);
        opts.Schema.For<SecretCiphertext>().Identity(x => x.Id);
    }
}
