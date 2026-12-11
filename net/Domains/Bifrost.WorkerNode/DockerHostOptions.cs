namespace Bifrost.WorkerNode;

public sealed class DockerHostOptions
{
    public const string SectionName = "Bifrost:Docker";

    /// <summary>
    /// Absolute workspace root on the Docker host. Used for <c>docker run -v</c>.
    /// When empty, the in-container working directory path is used (same-path bind mounts).
    /// </summary>
    public string HostWorkspaceRoot { get; set; } = "";

    public DockerSshOptions Ssh { get; set; } = new();
}

public sealed class DockerSshOptions
{
    /// <summary>
    /// Absolute host path to the SSH directory (typically the user's <c>~/.ssh</c>).
    /// Compose must bind-mount this same path into the worker so Docker-outside-Docker
    /// <c>-v</c> arguments resolve on the host.
    /// </summary>
    public string HostDirectory { get; set; } = "";

    /// <summary>
    /// Key filenames under <see cref="HostDirectory"/> to expose to script containers at
    /// <c>/root/.ssh/&lt;name&gt;</c>.
    /// </summary>
    public List<string> Keys { get; set; } = [];

    /// <summary>
    /// ssh_config content mounted into the script container at <c>/root/.ssh/config</c>.
    /// </summary>
    public string Config { get; set; } = "";
}
