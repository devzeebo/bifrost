using Orchestraion;
using Orchestraion.Ai;
using Orchestraion.Configuration;
using Orchestraion.DelegateWorkflow.Execution;
using Orchestraion.DelegateWorkflow.Plugins;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.Wake.Contracts;
using JasperFx;
using JasperFx.CodeGeneration;
using Marten;
using Microsoft.AspNetCore.Mvc;
using Wolverine;
using Wolverine.Marten;

var builder = WebApplication.CreateBuilder(args);
// Docker mounts the config file directly at this path.
builder.Configuration.AddYamlConfigFile("/etc/orchestraion/config.yaml", optional: true);

var connectionString =
    builder.Configuration["ConnectionStrings:Marten"]
    ?? throw new InvalidOperationException("Connection string 'Marten' is required.");

var socketPath = builder.Configuration["Orchestraion:BusSocket"] ?? "/run/orchestraion/bus.sock";

builder
    .Services.AddMarten(opts =>
    {
        opts.Connection(connectionString);
        MartenConfiguration.Configure(opts);
    })
    .IntegrateWithWolverine()
    .ApplyAllDatabaseChangesOnStartup();

builder.Host.UseWolverine(opts =>
{
    opts.ApplicationAssembly = typeof(MartenConfiguration).Assembly;
    opts.CodeGeneration.TypeLoadMode = TypeLoadMode.Static;
    opts.CodeGeneration.GeneratedCodeOutputPath = Path.GetFullPath(
        Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "Internal", "Generated")
    );
    opts.Discovery.IncludeAssembly(typeof(MartenConfiguration).Assembly);
    opts.Policies.AutoApplyTransactions();
    opts.Policies.AlwaysMakeScheduledMessagesDurable();

    // Serialize advance against cancel so a sub-workflow cannot be scheduled mid-cancel.
    opts.LocalQueue("attached-delegate-workflow").Sequential().UseDurableInbox();
    opts.PublishMessage<AdvanceDelegateWorkflowExecution>().ToLocalQueue("attached-delegate-workflow");
    opts.PublishMessage<CancelAttachedDelegateWorkflowRoot>().ToLocalQueue("attached-delegate-workflow");

    opts.UseOrchestraionBus().ListenFor<TrackedWorkItemTerminal>().ListenFor<WakeNode>();
});

builder.Services.AddRpcHost(options =>
{
    options.SocketPath = socketPath;
    options.LaunchProcesses = false;
    options.WaitForReadyOnStart = false;
    options.Instances = [new RpcInstanceOptions { Id = "delegate-workflows", Role = RpcRole.Primary }];
});

builder.Services.AddMessageBus();
builder.Services.AddWolverineHttp();
builder.Services.AddOrchestraionAi(builder.Configuration);
builder.Services.AddDelegateWorkflowGitProviderPlugin(builder.Configuration);
builder.Services.AddDelegateWorkflowContent(builder.Configuration);
builder.Services.AddDelegateWorkflowHandlers();

var app = builder.Build();

app.Use(
    async (context, next) =>
    {
        try
        {
            await next();
        }
        catch (Exception ex) when (Problem(ex) is { } problem)
        {
            context.Response.StatusCode = problem.Status!.Value;
            await context.Response.WriteAsJsonAsync(problem);
        }
    }
);

app.MapWolverineEndpoints();

if (args is ["codegen", ..])
{
    return await app.RunJasperFxCommands(args);
}

app.Run();
return 0;

static ProblemDetails? Problem(Exception ex) =>
    ex switch
    {
        CommandValidationException
        or Orchestraion.DelegateWorkflow.Contracts.ContractValidationException => new ProblemDetails
        {
            Status = StatusCodes.Status400BadRequest,
            Title = "Invalid command",
            Detail = ex.Message,
        },
        NotFoundException => new ProblemDetails
        {
            Status = StatusCodes.Status404NotFound,
            Title = "Not found",
            Detail = ex.Message,
        },
        ConcurrencyConflictException => new ProblemDetails
        {
            Status = StatusCodes.Status409Conflict,
            Title = "Conflict",
            Detail = ex.Message,
        },
        JasperFx.Events.EventStreamUnexpectedMaxEventIdException => new ProblemDetails
        {
            Status = StatusCodes.Status409Conflict,
            Title = "Conflict",
            Detail = "Delegate workflow changed since it was opened.",
        },
        _ => null,
    };

public partial class Program;
