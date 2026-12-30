using Microsoft.Extensions.DependencyInjection;
using Wolverine;

namespace Orchestraion.MessageBus;

public static class OrchestraionBusWolverineExtensions
{
    extension(WolverineOptions opts)
    {
        /// <summary>
        /// Registers the Wolverine transport that sends through <see cref="IOrchestraionBus"/>
        /// and can listen by turning bus deliveries into Wolverine handler calls.
        /// </summary>
        public OrchestraionBusConfiguration UseOrchestraionBus()
        {
            ArgumentNullException.ThrowIfNull(opts);
            opts.Transports.Add(new OrchestraionBusTransport());
            return new OrchestraionBusConfiguration(opts);
        }
    }
}

public sealed class OrchestraionBusConfiguration
{
    readonly WolverineOptions _opts;

    internal OrchestraionBusConfiguration(WolverineOptions opts) => _opts = opts;

    /// <summary>
    /// Delivers this bus message type into a local <c>Handle</c> method.
    /// Register this before <see cref="MessageBusRouter"/> is built.
    /// </summary>
    public OrchestraionBusConfiguration ListenFor<T>()
        where T : class
    {
        _opts.Services.AddMessageBusSubscriber<T>(
            async (sp, message, ct) =>
            {
                await using var scope = sp.CreateAsyncScope();
                await scope
                    .ServiceProvider.GetRequiredService<IMessageBus>()
                    .InvokeAsync(message, ct);
            }
        );
        return this;
    }
}
