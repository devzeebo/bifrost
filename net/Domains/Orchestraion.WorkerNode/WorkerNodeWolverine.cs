using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.WorkItems.Contracts;
using JasperFx;
using JasperFx.CodeGeneration;
using Wolverine;
using Wolverine.Runtime.Heartbeat;
using Wolverine.Sqlite;

namespace Orchestraion.WorkerNode;

public static class WorkerNodeWolverine
{
    public static void Configure(WolverineOptions opts, string outboxPath, Guid nodeId)
    {
        var directory = Path.GetDirectoryName(outboxPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        opts.ApplicationAssembly = typeof(WorkerNodeWolverine).Assembly;
        opts.CodeGeneration.TypeLoadMode = TypeLoadMode.Static;
        opts.CodeGeneration.GeneratedCodeOutputPath = Path.GetFullPath(
            Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Internal", "Generated")
        );
        opts.ServiceName = nodeId.ToString();

        opts.PersistMessagesWithSqlite($"Data Source={outboxPath}")
            .OverrideAutoCreateResources(AutoCreate.CreateOrUpdate);

        opts.Policies.UseDurableLocalQueues();
        opts.Policies.UseDurableOutboxOnAllSendingEndpoints();
        opts.Policies.AlwaysMakeScheduledMessagesDurable();

        // Harness runs are long-lived; the worker only hosts short registration
        // handlers besides ExecuteHarness.
        opts.DefaultExecutionTimeout = TimeSpan.FromDays(1);

        opts.Discovery.IncludeAssembly(typeof(WorkerNodeWolverine).Assembly);

        // Claimed jobs run concurrently. Do not inherit Wolverine's default
        // max(processor count, 5) cap. Wolverine starts one reader task per
        // parallel slot, so int.MaxValue cannot boot; 1024 is far above that
        // default and above concurrent docker runs the host can sustain.
        opts.LocalQueueFor<ExecuteHarness>().MaximumParallelMessages(1024);

        opts.EnableHeartbeats(TimeSpan.FromSeconds(1));
        opts.UseOrchestraionBus();
        opts.PublishMessage<WorkerNodeRegistered.Command>().To(OrchestraionBusEndpoint.Address);
        opts.PublishMessage<WolverineHeartbeat>().To(OrchestraionBusEndpoint.Address);
        opts.PublishMessage<StartTrackedWorkItemApi.Command>().To(OrchestraionBusEndpoint.Address);
        opts.PublishMessage<SucceedTrackedWorkItemApi.Command>().To(OrchestraionBusEndpoint.Address);
        opts.PublishMessage<FailTrackedWorkItemApi.Command>().To(OrchestraionBusEndpoint.Address);
        opts.PublishMessage<SucceedRunApi.Command>().To(OrchestraionBusEndpoint.Address);
        opts.PublishMessage<FailRunApi.Command>().To(OrchestraionBusEndpoint.Address);
        opts.PublishMessage<ReplaceRunMetadataApi.Command>().To(OrchestraionBusEndpoint.Address);
        opts.PublishMessage<ReplaceRunDataApi.Command>().To(OrchestraionBusEndpoint.Address);
        opts.PublishMessage<ReplaceWorkItemDataApi.Command>().To(OrchestraionBusEndpoint.Address);
    }
}
