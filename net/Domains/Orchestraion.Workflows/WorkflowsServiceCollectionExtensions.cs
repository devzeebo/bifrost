using Orchestraion.MessageBus;
using Orchestraion.Workflows.Content;
using Orchestraion.Workflows.Git;
using Microsoft.Extensions.Configuration;
using Orchestraion.Rpc;
using Orchestraion.Workflows.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Wolverine;

namespace Orchestraion;

public static class WorkflowsServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers workflow handlers that deserialize <see cref="BusMessage"/> payloads into Api contracts
        /// and invoke them through Wolverine.
        /// </summary>
        public IServiceCollection AddWorkflowHandlers()
        {
            ArgumentNullException.ThrowIfNull(services);

            services.Command<CreateWorkflowApi.Command>();
            services.Command<SaveWorkflowApi.Command>();
            services.Command<DeleteWorkflowApi.Command>();
            services.Command<SyncWorkflowApi.Command>();
            services.Command<SetWorkflowSourceApi.Command>();
            services.Command<PublishWorkflowVersionApi.Command>();
            services.Command<CreateAttachedWorkItemApi.Command>();
            services.Command<StartAttachedWorkflowApi.Command>();
            services.Command<CancelAttachedWorkflowRootApi.Command>();

            services.Query<GetWorkflowApi.Query, GetWorkflowApi.Response>();
            services.Query<ListWorkflowsApi.Query, ListWorkflowsApi.Response>();
            services.Query<ListWorkflowVersionsApi.Query, ListWorkflowVersionsApi.Response>();
            return services;
        }

        /// <summary>
        /// Registers repo-backed workflow content services. The git provider itself is registered by
        /// <see cref="GitProviderPluginServiceCollectionExtensions.AddWorkflowGitProviderPlugin"/>.
        /// </summary>
        public IServiceCollection AddWorkflowContent(IConfiguration configuration)
        {
            ArgumentNullException.ThrowIfNull(services);
            services.Configure<WorkflowRepositoryOptions>(
                configuration.GetSection(WorkflowRepositoryOptions.SectionName)
            );
            services.AddSingleton<WorkflowContentStore>();
            services.AddSingleton<WorkflowResolver>();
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
                    catch (CommandValidationException ex)
                    {
                        throw new BusException(
                            new BusError { Code = BusErrorCodes.Validation, Message = ex.Message }
                        );
                    }
                    catch (ContractValidationException ex)
                    {
                        throw new BusException(
                            new BusError { Code = BusErrorCodes.Validation, Message = ex.Message }
                        );
                    }
                    catch (NotFoundException ex)
                    {
                        throw new BusException(
                            new BusError { Code = BusErrorCodes.NotFound, Message = ex.Message }
                        );
                    }
                    catch (ConcurrencyConflictException ex)
                    {
                        throw new BusException(
                            new BusError { Code = BusErrorCodes.Conflict, Message = ex.Message }
                        );
                    }
                    catch (JasperFx.Events.EventStreamUnexpectedMaxEventIdException)
                    {
                        throw new BusException(
                            new BusError
                            {
                                Code = BusErrorCodes.Conflict,
                                Message = "Workflow changed since it was opened.",
                            }
                        );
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
                    catch (CommandValidationException ex)
                    {
                        throw new BusException(
                            new BusError { Code = BusErrorCodes.Validation, Message = ex.Message }
                        );
                    }
                    catch (ContractValidationException ex)
                    {
                        throw new BusException(
                            new BusError { Code = BusErrorCodes.Validation, Message = ex.Message }
                        );
                    }
                    catch (NotFoundException ex)
                    {
                        throw new BusException(
                            new BusError { Code = BusErrorCodes.NotFound, Message = ex.Message }
                        );
                    }
                    catch (ConcurrencyConflictException ex)
                    {
                        throw new BusException(
                            new BusError { Code = BusErrorCodes.Conflict, Message = ex.Message }
                        );
                    }
                }
            );
        }
    }
}
