using Orchestraion;
using Orchestraion.Configuration;
using Orchestraion.MessageBus;
using Orchestraion.Rpc;
using Orchestraion.Secrets.Crypto;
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

var masterKey = builder.Configuration["Orchestraion:Secrets:MasterKey"];
if (string.IsNullOrWhiteSpace(masterKey))
{
    throw new InvalidOperationException("Orchestraion:Secrets:MasterKey is required.");
}

var socketPath = builder.Configuration["Orchestraion:BusSocket"] ?? "/run/orchestraion/bus.sock";

builder.Services.AddSingleton<ISecretProtector>(_ => new SecretProtector(masterKey));
builder.Services.AddSingleton<ISecretsTransportKey, SecretsTransportKey>();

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
    options.Instances = [new RpcInstanceOptions { Id = "secrets", Role = RpcRole.Primary }];
});

builder.Services.AddMessageBus();
builder.Services.AddWolverineHttp();
builder.Services.AddSecretsHandlers();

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
            await Problem(context, StatusCodes.Status400BadRequest, "Invalid command", ex.Message);
        }
        catch (ExistingStreamIdCollisionException ex)
        {
            await Problem(
                context,
                StatusCodes.Status400BadRequest,
                "Invalid command",
                $"{ex.Id} already exists."
            );
        }
        catch (NotFoundException ex)
        {
            await Problem(context, StatusCodes.Status404NotFound, "Not found", ex.Message);
        }
        catch (ConcurrencyConflictException ex)
        {
            await Problem(context, StatusCodes.Status409Conflict, "Conflict", ex.Message);
        }
        catch (JasperFx.Events.EventStreamUnexpectedMaxEventIdException)
        {
            await Problem(
                context,
                StatusCodes.Status409Conflict,
                "Conflict",
                "Changed since it was opened."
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

static Task Problem(HttpContext context, int status, string title, string detail)
{
    context.Response.StatusCode = status;
    return context.Response.WriteAsJsonAsync(
        new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
        }
    );
}

public partial class Program;
