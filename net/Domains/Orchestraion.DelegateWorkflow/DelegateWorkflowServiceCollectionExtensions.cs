using Orchestraion.DelegateWorkflow.Content;
using Orchestraion.DelegateWorkflow.Execution;
using Orchestraion.DelegateWorkflow.ValueObjects;
using Orchestraion.MessageBus;
using Orchestraion.Rpc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Wolverine;

namespace Orchestraion;

public static class DelegateWorkflowServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers delegate workflow handlers that deserialize <see cref="BusMessage"/> payloads into
        /// Api contracts and invoke them through Wolverine.
        /// </summary>
        public IServiceCollection AddDelegateWorkflowHandlers()
        {
            ArgumentNullException.ThrowIfNull(services);

            services.Command<CreateDelegateWorkflowApi.Command>();
            services.Command<SaveDelegateWorkflowApi.Command>();
            services.Command<DeleteDelegateWorkflowApi.Command>();
            services.Command<SyncDelegateWorkflowApi.Command>();
            services.Command<SetDelegateWorkflowSourceApi.Command>();
            services.Command<PublishDelegateWorkflowVersionApi.Command>();
            services.Command<CreateAttachedDelegateWorkItemApi.Command>();
            services.Command<StartAttachedDelegateWorkflowApi.Command>();
            services.Command<CancelAttachedDelegateWorkflowRootApi.Command>();

            services.Query<GetDelegateWorkflowApi.Query, GetDelegateWorkflowApi.Response>();
            services.Query<ListDelegateWorkflowsApi.Query, ListDelegateWorkflowsApi.Response>();
            services.Query<
                ListDelegateWorkflowVersionsApi.Query,
                ListDelegateWorkflowVersionsApi.Response
            >();
            return services;
        }

        /// <summary>
        /// Registers repo-backed delegate workflow content and execution services. The git provider
        /// itself is registered by <c>AddDelegateWorkflowGitProviderPlugin</c>.
        /// </summary>
        public IServiceCollection AddDelegateWorkflowContent(IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            services.Configure<DelegateWorkflowRepositoryOptions>(
                configuration.GetSection(DelegateWorkflowRepositoryOptions.SectionName)
            );
            services.Configure<DelegateExecutionOptions>(
                configuration.GetSection(DelegateExecutionOptions.SectionName)
            );
            services.AddSingleton<DelegateWorkflowContentStore>();
            services.AddSingleton<DelegateWorkflowResolver>();
            services.AddSingleton<ISubWorkflowCatalog, BusSubWorkflowCatalog>();
            services.AddSingleton<INodeTransformerRunner>(_ => new NodeTransformerRunner());
            services.AddSingleton<IDelegateGateScriptRunner>(sp => new NodeDelegateGateScriptRunner(sp.GetRequiredService<IOrchestraionBus>()));
            services.AddSingleton<IDelegateAdvanceScheduler, WolverineDelegateAdvanceScheduler>();
            services.AddSingleton<IDelegateWorkflowRouter, ModelDelegateWorkflowRouter>();
            return services;
        }

        void Command<TCommand>()
            where TCommand : class
        {
            services.AddMessageBusHandler<TCommand>(
                async (sp, command, ct) =>
                {
                    await using var scope = sp.CreateAsyncScope();
                    try
                    {
                        await scope
                            .ServiceProvider.GetRequiredService<IMessageBus>()
                            .InvokeAsync(command, ct);
                    }
                    catch (Exception ex) when (ToBusError(ex) is { } error)
                    {
                        throw new BusException(error);
                    }
                }
            );
        }

        void Query<TQuery, TResponse>()
            where TQuery : class
        {
            services.AddMessageBusHandler<TQuery, TResponse>(
                async (sp, query, ct) =>
                {
                    await using var scope = sp.CreateAsyncScope();
                    try
                    {
                        return await scope
                            .ServiceProvider.GetRequiredService<IMessageBus>()
                            .InvokeAsync<TResponse>(query, ct);
                    }
                    catch (Exception ex) when (ToBusError(ex) is { } error)
                    {
                        throw new BusException(error);
                    }
                }
            );
        }
    }

    static BusError? ToBusError(Exception ex) =>
        ex switch
        {
            CommandValidationException or ContractValidationException => new BusError
            {
                Code = BusErrorCodes.Validation,
                Message = ex.Message,
            },
            NotFoundException => new BusError { Code = BusErrorCodes.NotFound, Message = ex.Message },
            ConcurrencyConflictException => new BusError
            {
                Code = BusErrorCodes.Conflict,
                Message = ex.Message,
            },
            JasperFx.Events.EventStreamUnexpectedMaxEventIdException => new BusError
            {
                Code = BusErrorCodes.Conflict,
                Message = "Delegate workflow changed since it was opened.",
            },
            _ => null,
        };
}
