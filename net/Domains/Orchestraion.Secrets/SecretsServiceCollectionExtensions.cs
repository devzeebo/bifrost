using Orchestraion.MessageBus;
using Orchestraion.Secrets.Contracts;
using Marten.Exceptions;
using Microsoft.Extensions.DependencyInjection;
using Wolverine;

namespace Orchestraion;

public static class SecretsServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers secrets handlers that deserialize <see cref="BusMessage"/> payloads into Api contracts
        /// and invoke them through Wolverine.
        /// </summary>
        public IServiceCollection AddSecretsHandlers()
        {
            ArgumentNullException.ThrowIfNull(services);

            services.Command<CreateSecretApi.Command>();
            services.Command<RenameSecretApi.Command>();
            services.Command<SetSecretValueApi.Command>();
            services.Command<DeleteSecretApi.Command>();

            services.Query<GetSecretApi.Query, GetSecretApi.Response>();
            services.Query<ListSecretsApi.Query, ListSecretsApi.Response>();
            services.Query<GetSecretsPublicKeyApi.Query, GetSecretsPublicKeyApi.Response>();
            services.Query<RevealSecretApi.Query, RevealSecretApi.Response>();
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
                    catch (Exception ex) when (Translate(ex) is { } busException)
                    {
                        throw busException;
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
                    catch (Exception ex) when (Translate(ex) is { } busException)
                    {
                        throw busException;
                    }
                }
            );
        }
    }

    static BusException? Translate(Exception ex) =>
        ex switch
        {
            CommandValidationException => Error(BusErrorCodes.Validation, ex.Message),
            ExistingStreamIdCollisionException collision => Error(
                BusErrorCodes.Validation,
                $"{collision.Id} already exists."
            ),
            NotFoundException => Error(BusErrorCodes.NotFound, ex.Message),
            ConcurrencyConflictException => Error(BusErrorCodes.Conflict, ex.Message),
            JasperFx.Events.EventStreamUnexpectedMaxEventIdException => Error(
                BusErrorCodes.Conflict,
                "Changed since it was opened."
            ),
            _ => null,
        };

    static BusException Error(string code, string message) =>
        new(new BusError { Code = code, Message = message });
}
