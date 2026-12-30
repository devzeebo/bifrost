using Microsoft.Extensions.Configuration;
using YamlDotNet.RepresentationModel;

namespace Orchestraion.Configuration;

public static class YamlConfigurationExtensions
{
    extension(IConfigurationBuilder builder)
    {
        /// <summary>
        /// Adds a YAML file as a configuration source. Mappings become <c>:</c>-separated keys and
        /// sequences become indexed keys. A missing file is ignored when <paramref name="optional"/> is set.
        /// </summary>
        public IConfigurationBuilder AddYamlConfigFile(string path, bool optional)
        {
            ArgumentNullException.ThrowIfNull(builder);
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            return builder.Add(new YamlConfigurationSource(path, optional));
        }
    }
}

sealed class YamlConfigurationSource(string path, bool optional) : IConfigurationSource
{
    public IConfigurationProvider Build(IConfigurationBuilder builder) =>
        new YamlConfigurationProvider(path, optional);
}

sealed class YamlConfigurationProvider(string path, bool optional) : ConfigurationProvider
{
    public override void Load()
    {
        if (!File.Exists(path))
        {
            if (optional)
            {
                Data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                return;
            }

            throw new FileNotFoundException($"Configuration file '{path}' was not found.", path);
        }

        var yaml = new YamlStream();
        using (var reader = new StreamReader(path))
        {
            yaml.Load(reader);
        }

        var data = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (yaml.Documents.Count > 0)
        {
            Flatten(yaml.Documents[0].RootNode, string.Empty, data);
        }

        Data = data;
    }

    static void Flatten(YamlNode node, string prefix, Dictionary<string, string?> data)
    {
        switch (node)
        {
            case YamlMappingNode mapping:
                foreach (var (key, value) in mapping.Children)
                {
                    var name = ((YamlScalarNode)key).Value ?? string.Empty;
                    Flatten(value, Join(prefix, name), data);
                }

                break;
            case YamlSequenceNode sequence:
                for (var i = 0; i < sequence.Children.Count; i++)
                {
                    Flatten(sequence.Children[i], Join(prefix, i.ToString()), data);
                }

                break;
            case YamlScalarNode scalar when prefix.Length > 0:
                data[prefix] = scalar.Value;
                break;
        }
    }

    static string Join(string prefix, string name) =>
        prefix.Length == 0 ? name : $"{prefix}{ConfigurationPath.KeyDelimiter}{name}";
}
