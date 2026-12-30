extern alias Workflows;

using Orchestraion.Tests.Support;
using Orchestraion.Workflows.Git;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;
using Workflows::Orchestraion.Workflows.Plugins;

namespace Orchestraion.Tests.Workflows;

public sealed class GitProviderPluginLoaderTests : IDisposable
{
    readonly GitPluginFixture _plugins = new();

    public void Dispose() => _plugins.Dispose();

    IServiceCollection Register(string? provider, params (string Key, string Value)[] settings)
    {
        var values = new Dictionary<string, string?>();
        if (provider is not null)
        {
            values["Workflows:Git:Provider"] = provider;
        }

        foreach (var (key, value) in settings)
        {
            values[$"Workflows:Git:Settings:{key}"] = value;
        }

        var config = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
        return new ServiceCollection().AddWorkflowGitProviderPlugin(config, _plugins.PluginsDirectory);
    }

    [Fact]
    public void loads_the_named_plugin_and_registers_it_as_the_git_provider()
    {
        _plugins.Build("MyNamedProvider", GitPluginFixture.SingleProvider());

        using var sp = Register("MyNamedProvider", ("cache", "/data")).BuildServiceProvider();
        var provider = sp.GetRequiredService<IWorkflowGitProvider>();

        provider.GetType().Name.ShouldBe("SampleProvider");
        provider.GetType().GetProperty("ProviderName")!.GetValue(provider).ShouldBe("MyNamedProvider");
        provider.GetType().GetProperty("Cache")!.GetValue(provider).ShouldBe("/data");
        sp.GetRequiredService<IWorkflowGitProvider>().ShouldBeSameAs(provider);
    }

    [Fact]
    public void the_plugin_shares_the_hosts_abstractions_assembly()
    {
        _plugins.Build("Shared", GitPluginFixture.SingleProvider());

        using var sp = Register("Shared").BuildServiceProvider();
        var provider = sp.GetRequiredService<IWorkflowGitProvider>();

        provider.GetType().Assembly.GetReferencedAssemblies()
            .ShouldContain(a => a.Name == typeof(IWorkflowGitProvider).Assembly.GetName().Name);
        provider.ShouldBeAssignableTo<IWorkflowGitProvider>();
    }

    [Fact]
    public void defaults_to_the_libgit2_plugin_when_no_provider_is_configured()
    {
        var ex = Should.Throw<InvalidOperationException>(() => Register(null));

        ex.Message.ShouldContain("libgit2");
        ex.Message.ShouldContain(Path.Combine("git", "libgit2", "libgit2.dll"));
    }

    [Fact]
    public void none_skips_loading()
    {
        var services = Register("none");

        services.ShouldNotContain(d => d.ServiceType == typeof(IWorkflowGitProvider));
    }

    [Fact]
    public void a_missing_plugin_dll_fails_with_the_expected_path()
    {
        var ex = Should.Throw<InvalidOperationException>(() => Register("Missing"));

        ex.Message.ShouldContain(Path.Combine("git", "Missing", "Missing.dll"));
    }

    [Theory]
    [InlineData("../evil")]
    [InlineData("a/b")]
    public void invalid_provider_names_are_rejected(string name)
    {
        Should.Throw<InvalidOperationException>(() => Register(name)).Message.ShouldContain("invalid");
    }

    [Fact]
    public void a_plugin_without_a_provider_type_fails()
    {
        _plugins.Build("Empty", "namespace Sample; public class Nothing {}");

        Should.Throw<InvalidOperationException>(() => Register("Empty"))
            .Message.ShouldContain("exports no public class");
    }

    [Fact]
    public void a_plugin_with_several_provider_types_fails()
    {
        _plugins.Build(
            "Many",
            "using Orchestraion.Workflows.Git;\nnamespace Sample;\n"
                + GitPluginFixture.ProviderClass("First")
                + GitPluginFixture.ProviderClass("Second")
        );

        Should.Throw<InvalidOperationException>(() => Register("Many"))
            .Message.ShouldContain("several providers");
    }

    [Fact]
    public async Task a_provider_that_cannot_be_constructed_fails_the_startup_check()
    {
        _plugins.Build(
            "Broken",
            $$"""
            using Orchestraion.Workflows.Git;
            namespace Sample;
            public sealed class BrokenProvider : IWorkflowGitProvider
            {
                public BrokenProvider() => throw new InvalidOperationException("boom");
                {{GitPluginFixture.ProviderBody}}
            }
            """
        );

        using var sp = Register("Broken").BuildServiceProvider();
        var check = sp.GetServices<IHostedService>().Single();

        var ex = await Should.ThrowAsync<InvalidOperationException>(() => check.StartAsync(default));
        ex.Message.ShouldContain("could not be created");
    }
}
