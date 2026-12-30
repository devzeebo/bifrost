using Microsoft.Extensions.Configuration;

namespace Orchestraion.Workflows.Git;

/// <summary>
/// Handed to a git provider plugin by the host. Providers can constructor-inject this to read the
/// free-form <c>settings</c> section from the host's config.yaml.
/// </summary>
/// <param name="Name">The provider (plugin) name selected in configuration.</param>
/// <param name="Settings">The provider-specific settings section; empty when none were configured.</param>
public sealed record WorkflowGitProviderContext(string Name, IConfigurationSection Settings);
