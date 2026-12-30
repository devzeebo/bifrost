using Orchestraion.Configuration;
using Orchestraion.GitHub.Documents;
using Marten;

namespace Orchestraion;

public static class MartenConfiguration
{
    public static void Configure(StoreOptions opts)
    {
        opts.DatabaseSchemaName = "github";
        opts.ApplyChangesLockId = MartenApplyChangesLock.ForSchema(opts.DatabaseSchemaName);
        opts.Schema.For<ArmedNodeWake>().Identity(x => x.Id);
        opts.Schema.For<ArmedNodeWake>().Index(x => x.WorkItemId);
        opts.Schema.For<ArmedNodeWake>().Index(x => x.PullNumber);
        opts.Schema.For<WebhookRule>().Identity(x => x.Id);
        opts.Schema.For<WebhookRule>().Index(x => x.Event);
    }
}
