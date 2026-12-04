extern alias Workflows;

using Microsoft.Extensions.Configuration;
using Shouldly;
using Workflows::Bifrost.Workflows.Plugins;

namespace Bifrost.Tests.Configuration;

public sealed class YamlConfigurationTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), $"bifrost-{Guid.NewGuid():N}.yaml");

    public void Dispose()
    {
        File.Delete(_file);
    }

    [Fact]
    public void flattens_mappings_and_sequences_into_keys()
    {
        File.WriteAllText(
            _file,
            """
            workflows:
              git:
                provider: MyProvider
                settings:
                  cacheDirectory: /tmp/x
                  retries: 3
                  hosts: [a, b]
            """
        );

        var config = new ConfigurationBuilder().AddYamlConfigFile(_file, optional: false).Build();

        config["Workflows:Git:Provider"].ShouldBe("MyProvider");
        config["Workflows:Git:Settings:CacheDirectory"].ShouldBe("/tmp/x");
        config["Workflows:Git:Settings:Retries"].ShouldBe("3");
        config["Workflows:Git:Settings:Hosts:1"].ShouldBe("b");
    }

    [Fact]
    public void missing_optional_file_yields_empty_configuration()
    {
        var config = new ConfigurationBuilder().AddYamlConfigFile(_file, optional: true).Build();

        config.AsEnumerable().ShouldBeEmpty();
    }

    [Fact]
    public void missing_required_file_throws()
    {
        Should.Throw<FileNotFoundException>(() =>
            new ConfigurationBuilder().AddYamlConfigFile(_file, optional: false).Build()
        );
    }
}
