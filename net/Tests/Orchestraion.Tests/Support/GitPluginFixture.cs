using System.Reflection;
using Orchestraion.Workflows.Git;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Orchestraion.Tests.Support;

/// <summary>Compiles throwaway git provider plugins into <c>plugins/git/&lt;name&gt;/&lt;name&gt;.dll</c>.</summary>
public sealed class GitPluginFixture : IDisposable
{
    public string PluginsDirectory { get; } =
        Path.Combine(Path.GetTempPath(), "orchestraion-plugins-" + Guid.NewGuid().ToString("N"));

    public const string ProviderBody =
        """
        public Task<string> ResolveRef(WorkflowSource source, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<GitCommitInfo>> ListCommits(WorkflowSource source, string? sinceCommit, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<IReadOnlyList<GitFile>> ReadTree(WorkflowSource source, string commit, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        public Task<GitCommitInfo> Commit(GitCommitRequest request, CancellationToken cancellationToken = default) => throw new NotSupportedException();
        """;

    /// <summary>A provider class that exposes the plugin's name and <c>settings:cache</c> value.</summary>
    public static string ProviderClass(string typeName) =>
        $$"""
        public sealed class {{typeName}}(WorkflowGitProviderContext context) : IWorkflowGitProvider
        {
            public string ProviderName => context.Name;
            public string? Cache => context.Settings["cache"];
            {{ProviderBody}}
        }
        """;

    public static string SingleProvider(string typeName = "SampleProvider") =>
        $"using Orchestraion.Workflows.Git;\nnamespace Sample;\n{ProviderClass(typeName)}";

    public string Build(string name, string source)
    {
        var folder = Path.Combine(PluginsDirectory, "git", name);
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"{name}.dll");

        var trusted = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(p => MetadataReference.CreateFromFile(p))
            .Append(MetadataReference.CreateFromFile(typeof(IWorkflowGitProvider).Assembly.Location));

        var compilation = CSharpCompilation.Create(
            name,
            [
                CSharpSyntaxTree.ParseText(
                    "global using System; global using System.Collections.Generic; "
                        + "global using System.Threading; global using System.Threading.Tasks;"
                ),
                CSharpSyntaxTree.ParseText(source),
            ],
            trusted,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)
        );
        var result = compilation.Emit(path);
        if (!result.Success)
        {
            throw new InvalidOperationException(
                string.Join(Environment.NewLine, result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error))
            );
        }

        return path;
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(PluginsDirectory, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
