using System.Reflection;
using System.Text.RegularExpressions;
using Orchestraion.Workflows.Git;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Orchestraion.DelegateWorkflow.Plugins;

public static partial class GitProviderPluginLoader
{
    public const string DefaultProvider = "libgit2";
    public const string NoProvider = "none";
    public const string ProviderKey = "DelegateWorkflows:Git:Provider";
    public const string SettingsKey = "DelegateWorkflows:Git:Settings";

    /// <summary>
    /// Resolves the plugin DLL path for a provider: <c>&lt;pluginsDirectory&gt;/git/&lt;name&gt;/&lt;name&gt;.dll</c>.
    /// </summary>
    public static string ResolvePath(string pluginsDirectory, string name)
    {
        if (!NamePattern().IsMatch(name))
        {
            throw new InvalidOperationException(
                $"Git provider name '{name}' is invalid; use letters, digits, '.', '_' or '-'."
            );
        }

        var path = Path.GetFullPath(Path.Combine(pluginsDirectory, "git", name, $"{name}.dll"));
        if (!File.Exists(path))
        {
            throw new InvalidOperationException(
                $"Git provider plugin '{name}' was not found at '{path}'. "
                    + $"Mount the plugin to <plugins>/git/{name}/{name}.dll (plugins directory: "
                    + $"'{Path.GetFullPath(pluginsDirectory)}'), or change '{ProviderKey}' in /etc/orchestraion/config.yaml."
            );
        }

        return path;
    }

    /// <summary>Loads the plugin assembly and returns its single concrete <see cref="IWorkflowGitProvider"/>.</summary>
    public static Type FindProviderType(string pluginPath)
    {
        Assembly assembly;
        Type[] exported;
        try
        {
            assembly = new GitPluginLoadContext(pluginPath).LoadFromAssemblyPath(pluginPath);
            exported = assembly.GetExportedTypes();
        }
        catch (Exception ex) when (ex is BadImageFormatException or FileLoadException or ReflectionTypeLoadException or FileNotFoundException)
        {
            throw new InvalidOperationException(
                $"Git provider plugin '{pluginPath}' could not be loaded: {ex.Message}",
                ex
            );
        }

        var providers = exported
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IWorkflowGitProvider).IsAssignableFrom(t))
            .ToList();
        return providers switch
        {
            [var single] => single,
            [] => throw new InvalidOperationException(
                $"Git provider plugin '{pluginPath}' exports no public class implementing "
                    + $"{typeof(IWorkflowGitProvider).FullName}. Do not ship a private copy of "
                    + "Orchestraion.Workflows.Git.Abstractions with the plugin."
            ),
            _ => throw new InvalidOperationException(
                $"Git provider plugin '{pluginPath}' exports several providers "
                    + $"({string.Join(", ", providers.Select(p => p.FullName))}); expected exactly one."
            ),
        };
    }

    /// <summary>Calls <c>AddWorkflowGitProvider&lt;providerType&gt;()</c> reflectively.</summary>
    public static void Register(IServiceCollection services, Type providerType)
    {
        var method = typeof(WorkflowGitProviderServiceCollectionExtensions)
            .GetMethods(BindingFlags.Public | BindingFlags.Static)
            .Single(m =>
                m is { Name: "AddWorkflowGitProvider", IsGenericMethodDefinition: true }
                && m.GetParameters() is [{ ParameterType: var p }]
                && p == typeof(IServiceCollection)
            );
        try
        {
            method.MakeGenericMethod(providerType).Invoke(null, [services]);
        }
        catch (Exception ex) when (ex is ArgumentException or TargetInvocationException)
        {
            throw new InvalidOperationException(
                $"Git provider type '{providerType.FullName}' could not be registered: {(ex.InnerException ?? ex).Message}",
                ex
            );
        }
    }

    [GeneratedRegex("^[A-Za-z0-9][A-Za-z0-9._-]*$")]
    private static partial Regex NamePattern();
}

public static class DelegateGitProviderPluginServiceCollectionExtensions
{
    extension(IServiceCollection services)
    {
        /// <summary>
        /// Loads the git provider named by <c>DelegateWorkflows:Git:Provider</c> (default <c>libgit2</c>) from
        /// <c>plugins/git/&lt;name&gt;/&lt;name&gt;.dll</c> and registers it. The special name <c>none</c>
        /// skips loading so the host can register its own <see cref="IWorkflowGitProvider"/>. Plugins are
        /// read from <paramref name="pluginsDirectory"/>, which defaults to <c>plugins</c> beside the app.
        /// </summary>
        public IServiceCollection AddDelegateWorkflowGitProviderPlugin(
            IConfiguration configuration,
            string? pluginsDirectory = null
        )
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);

            var name = configuration[GitProviderPluginLoader.ProviderKey];
            if (string.IsNullOrWhiteSpace(name))
            {
                name = GitProviderPluginLoader.DefaultProvider;
            }

            services.AddHostedService<GitProviderStartupCheck>();
            if (name == GitProviderPluginLoader.NoProvider)
            {
                return services;
            }

            var path = GitProviderPluginLoader.ResolvePath(
                pluginsDirectory ?? Path.Combine(AppContext.BaseDirectory, "plugins"),
                name
            );
            var providerType = GitProviderPluginLoader.FindProviderType(path);

            services.AddSingleton(
                new WorkflowGitProviderContext(
                    name,
                    configuration.GetSection(GitProviderPluginLoader.SettingsKey)
                )
            );
            GitProviderPluginLoader.Register(services, providerType);
            return services;
        }
    }
}

/// <summary>Resolves the provider at startup so plugin construction errors fail fast.</summary>
sealed class GitProviderStartupCheck(IServiceProvider services) : IHostedService
{
    public Task StartAsync(CancellationToken cancellationToken)
    {
        try
        {
            services.GetRequiredService<IWorkflowGitProvider>();
        }
        catch (Exception ex)
        {
            throw new InvalidOperationException(
                $"The delegate workflow git provider could not be created: {ex.Message}",
                ex
            );
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
