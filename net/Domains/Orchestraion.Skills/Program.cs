using Orchestraion;
using Orchestraion.Ai;
using Orchestraion.Capabilities.Commands;
using Orchestraion.Capabilities.Editor;
using Orchestraion.Capabilities.Evals;
using Orchestraion.Configuration;
using Orchestraion.MessageBus;
using Orchestraion.Rpc;
using JasperFx;
using JasperFx.CodeGeneration;
using Marten;
using Marten.Exceptions;
using Microsoft.AspNetCore.Mvc;
using Wolverine;
using Wolverine.Marten;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddVariableExpansion();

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
});

builder.Services.AddRpcHost(options =>
{
    options.SocketPath = socketPath;
    options.LaunchProcesses = false;
    options.WaitForReadyOnStart = false;
    options.Instances = [new RpcInstanceOptions { Id = "skills", Role = RpcRole.Primary }];
});

builder.Services.AddMessageBus();
builder.Services.AddWolverineHttp();
builder.Services.AddOrchestraionAi(builder.Configuration);
builder.Services.AddCapabilityEditor(builder.Configuration);
builder.Services.AddEvalRuns();
builder.Services.AddSkillsHandlers();

var app = builder.Build();

app.Use(
    async (context, next) =>
    {
        try
        {
            await next();
        }
        catch (CommandValidationException ex)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid command",
                    Detail = ex.Message,
                }
            );
        }
        catch (ContractValidationException ex)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid command",
                    Detail = ex.Message,
                }
            );
        }
        catch (ExistingStreamIdCollisionException ex)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid command",
                    Detail = $"Capability {ex.Id} already exists.",
                }
            );
        }
        catch (Exception ex) when (CapabilityNames.TryGetConflictingName(ex, out var name))
        {
            await using var session = context
                .RequestServices.GetRequiredService<IDocumentStore>()
                .QuerySession();
            var detail = await CapabilityNames.ConflictDetail(session, name);
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = "Invalid command",
                    Detail = detail,
                }
            );
        }
        catch (CapabilityEditorException ex)
        {
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status502BadGateway,
                    Title = "Capability editor unavailable",
                    Detail = ex.Message,
                }
            );
        }
        catch (ModelClientException ex)
        {
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
            await context.Response.WriteAsJsonAsync(
                new ProblemDetails
                {
                    Status = StatusCodes.Status502BadGateway,
                    Title = "Eval model unavailable",
                    Detail = ex.Message,
                }
            );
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

public partial class Program;
