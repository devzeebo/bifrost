using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Orchestraion.Workflows.Git;

public static class WorkflowGitProviderServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>Registers (replacing any previous registration) the git provider used by the workflows service.</summary>
        public IServiceCollection AddWorkflowGitProvider<TProvider>()
            where TProvider : class, IWorkflowGitProvider
        {
            ArgumentNullException.ThrowIfNull(services);
            services.RemoveAll<IWorkflowGitProvider>();
            services.AddSingleton<IWorkflowGitProvider, TProvider>();
            return services;
        }

        public IServiceCollection AddWorkflowGitProvider(
            Func<IServiceProvider, IWorkflowGitProvider> factory
        )
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(factory);
            services.RemoveAll<IWorkflowGitProvider>();
            services.AddSingleton(factory);
            return services;
        }
    }
}
