using Orchestraion.Configuration;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.WorkerNode;
using JasperFx;
using JasperFx.Resources;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Wolverine;

var builder = Host.CreateApplicationBuilder(args);
// Docker mounts the config file directly at this path.
builder.Configuration.AddYamlConfigFile("/etc/orchestraion/config.yaml", optional: true);

var socketPath = string.IsNullOrWhiteSpace(builder.Configuration["Orchestraion:BusSocket"])
    ? "/run/orchestraion/bus.sock"
    : builder.Configuration["Orchestraion:BusSocket"]!;
var outboxPath = string.IsNullOrWhiteSpace(builder.Configuration["Orchestraion:OutboxPath"])
    ? "worker-node.db"
    : builder.Configuration["Orchestraion:OutboxPath"]!;
var nodeId = WorkerNodeIdentityStore.Resolve(
    outboxPath,
    builder.Configuration["Orchestraion:NodeId"]
);

builder.Services.Configure<HarnessHostOptions>(
    builder.Configuration.GetSection(HarnessHostOptions.SectionName)
);
builder.Services.Configure<DockerHostOptions>(
    builder.Configuration.GetSection(DockerHostOptions.SectionName)
);
builder.Services.AddSingleton(new WorkerNodeIdentity { Id = nodeId });
builder.Services.AddSingleton<IHarnessAcceptStore>(_ => new HarnessAcceptStore(outboxPath));
builder.Services.AddSingleton<IHarnessRunGate, HarnessRunGate>();
builder.Services.AddSingleton<IHarnessProcessRunner, HarnessProcessRunner>();
builder.Services.AddSingleton<ISkillDocumentCache, SkillDocumentCache>();
builder.Services.AddSingleton<IExecutionLogBroker, ExecutionLogBroker>();
builder.Services.AddSingleton<IHarnessJobScheduler, WolverineHarnessJobScheduler>();

builder.Services.AddRpcHost(options =>
{
    options.SocketPath = socketPath;
    options.LaunchProcesses = false;
    options.WaitForReadyOnStart = true;
    options.Instances = [new RpcInstanceOptions { Id = "worker", Role = RpcRole.Primary }];
});

builder.Services.AddMessageBus();
builder.Services.AddMessageBusHandler<ExecuteClaimedWorkApi.Command>(
    async (sp, command, ct) =>
    {
        await ExecuteClaimedWorkHandler.Handle(
            command,
            sp.GetRequiredService<IOrchestraionBus>(),
            sp.GetRequiredService<IHarnessJobScheduler>(),
            sp.GetRequiredService<WorkerNodeIdentity>(),
            sp.GetRequiredService<IHarnessAcceptStore>()
        );
    }
);
builder.Services.AddMessageBusHandler<KillHarnessProcessesApi.Command>(
    async (sp, command, _) =>
    {
        await KillHarnessProcessesHandler.Handle(
            command,
            sp.GetRequiredService<WorkerNodeIdentity>(),
            sp.GetRequiredService<IHarnessAcceptStore>(),
            sp.GetRequiredService<IHarnessRunGate>()
        );
    }
);
builder.Services.AddMessageBusHandler<SubscribeRunExecutionLogApi.Command>(
    async (sp, command, _) =>
    {
        await sp.GetRequiredService<IExecutionLogBroker>().Subscribe(command);
    }
);
builder.Services.AddMessageBusHandler<UnsubscribeRunExecutionLogApi.Command>(
    async (sp, command, _) =>
    {
        await sp.GetRequiredService<IExecutionLogBroker>().Unsubscribe(command);
    }
);
builder.Services.AddResourceSetupOnStartup();

builder.UseWolverine(opts => WorkerNodeWolverine.Configure(opts, outboxPath, nodeId));
builder.Services.AddHostedService<WorkerRegistrationService>();

var host = builder.Build();
return await host.RunJasperFxCommands(args);
