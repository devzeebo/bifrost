using Orchestraion.MessageBus;
using Orchestraion.Tests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Orchestraion.Tests;

static class TestMessageBusExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Registers a test-local <see cref="LoopbackOrchestraionBus"/> as <see cref="IOrchestraionBus"/>.
        /// Prefer registering handlers via <c>AddMessageBusHandler</c> first so the Abstractions
        /// router factory can wire them; if none are present, installs an empty router.
        /// </summary>
        public IServiceCollection AddLoopbackOrchestraionBus()
        {
            ArgumentNullException.ThrowIfNull(services);

            if (!services.Any(d => d.ServiceType == typeof(MessageBusRouter)))
            {
                services.AddSingleton(new MessageBusRouter());
            }

            services.TryAddSingleton<IOrchestraionBus, LoopbackOrchestraionBus>();
            return services;
        }
    }
}
