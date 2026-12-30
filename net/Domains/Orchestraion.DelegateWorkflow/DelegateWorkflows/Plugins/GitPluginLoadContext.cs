using System.Reflection;
using System.Runtime.Loader;

namespace Orchestraion.DelegateWorkflow.Plugins;

/// <summary>
/// Loads a git provider plugin and its private dependencies. Contract assemblies (the Git abstractions
/// and Microsoft.Extensions.*) and anything the host already loaded are shared with the default context
/// so types such as <c>IWorkflowGitProvider</c> keep the same identity on both sides.
/// </summary>
public sealed class GitPluginLoadContext(string pluginPath)
    : AssemblyLoadContext($"git-plugin:{Path.GetFileNameWithoutExtension(pluginPath)}")
{
    const string AbstractionsAssembly = "Orchestraion.Workflows.Git.Abstractions";
    const string ExtensionsPrefix = "Microsoft.Extensions.";

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name;
        if (name is null)
        {
            return null;
        }

        var loaded = Default.Assemblies.FirstOrDefault(a => a.GetName().Name == name);
        if (loaded is not null)
        {
            return loaded;
        }

        if (name == AbstractionsAssembly || name.StartsWith(ExtensionsPrefix, StringComparison.Ordinal))
        {
            try
            {
                return Default.LoadFromAssemblyName(assemblyName);
            }
            catch (FileNotFoundException)
            {
                // The host does not provide it; fall back to the plugin's own copy.
            }
        }

        var path = _resolver.ResolveAssemblyToPath(assemblyName);
        return path is null ? null : LoadFromAssemblyPath(path);
    }

    protected override nint LoadUnmanagedDll(string unmanagedDllName)
    {
        var path = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return path is null ? nint.Zero : LoadUnmanagedDllFromPath(path);
    }

    readonly AssemblyDependencyResolver _resolver = new(pluginPath);
}
