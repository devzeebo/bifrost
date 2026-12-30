namespace Orchestraion.WorkerNode;

public sealed class DockerHostOptions
{
    public const string SectionName = "Orchestraion:Docker";

    /// <summary>
    /// Absolute workspace root for nested <c>docker run -v</c> sources.
    /// When empty (Sysbox DinD default), the worker's <c>WorkingDirectory</c> is used
    /// so mounts are same-path inside the worker. Set only when the nested daemon
    /// sees a different path layout than the worker process.
    /// </summary>
    public string HostWorkspaceRoot { get; set; } = "";

    public DockerSshOptions Ssh { get; set; } = new();
}

public sealed class DockerSshOptions
{
    /// <summary>
    /// Absolute path to the SSH directory as seen inside the worker (typically the
    /// user's <c>~/.ssh</c> bind-mounted at the same absolute path). Nested
    /// <c>docker run -v</c> uses this path directly under Sysbox DinD.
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
