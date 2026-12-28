using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bifrost.MessageBus;
using Bifrost.Orchestrator.Contracts;
using Bifrost.Rpc;
using Bifrost.Secrets.Contracts;
using Bifrost.WorkItems.Contracts;
using Microsoft.Extensions.Options;

namespace Bifrost.WorkerNode;

public sealed record ExecuteHarness
{
    public required Guid WorkItemId { get; init; }
    public required Guid RunId { get; init; }
}

public static class ExecuteHarnessHandler
{
    public const string BifrostNodeImage = "bifrost/node";
    public const string ContainerInput = "/agent/input";
    public const string ContainerOutput = "/agent/output";
    const int TranscriptByteCap = 256 * 1024;

    public static async Task Handle(
        ExecuteHarness command,
        IBifrostBus bus,
        WorkerNodeIdentity identity,
        IHarnessAcceptStore accepts,
        IHarnessRunGate runs,
        HarnessExecutionSlot slot,
        IHarnessProcessRunner runner,
        ISkillDocumentCache skills,
        IOptions<HarnessHostOptions> harnessOptions,
        IOptions<DockerHostOptions> dockerOptions,
        IExecutionLogBroker executionLogs,
        CancellationToken cancellationToken
    )
    {
        var state = accepts.GetState(command.WorkItemId, command.RunId);
        if (state is HarnessAcceptState.Concluded or null)
        {
            return;
        }

        await using var _ = await slot.Acquire(cancellationToken).ConfigureAwait(false);

        state = accepts.GetState(command.WorkItemId, command.RunId);
        if (state is HarnessAcceptState.Concluded or null)
        {
            return;
        }

        using var runGate = runs.Begin(command.RunId, cancellationToken, out var runToken);
        var actor = WorkItemLifecycleActors.ForWorker(identity.Id);

        if (state is HarnessAcceptState.Running)
        {
            var recovery = await DecideRecovery(bus, identity.Id, command).ConfigureAwait(false);
            switch (recovery)
            {
                case RecoveryAction.Skip:
                    accepts.MarkConcluded(command.WorkItemId, command.RunId);
                    return;
                case RecoveryAction.FailInterrupted:
                    await Fail(
                            bus,
                            command,
                            actor,
                            "harness ended without a clean exit after the item was already running",
                            runToken
                        )
                        .ConfigureAwait(false);
                    accepts.MarkConcluded(command.WorkItemId, command.RunId);
                    return;
                case RecoveryAction.ResumeAsFirstAttempt:
                    break;
            }
        }
        else if (!accepts.TryBeginRunning(command.WorkItemId, command.RunId))
        {
            return;
        }

        SecretSocketBroker? secretsBroker = null;
        try
        {
            if (!await StillHeld(bus, identity.Id, command).ConfigureAwait(false))
            {
                accepts.MarkConcluded(command.WorkItemId, command.RunId);
                return;
            }

            if (!await RunStillOpen(bus, command).ConfigureAwait(false))
            {
                accepts.MarkConcluded(command.WorkItemId, command.RunId);
                return;
            }

            var workItem = await bus.Request<GetWorkItemApi.Query, GetWorkItemApi.Response>(
                    new GetWorkItemApi.Query { Id = command.WorkItemId },
                    runToken
                )
                .ConfigureAwait(false);

            var opts = harnessOptions.Value;
            var script = TryReadScriptWorkload(workItem.Data);
            var style = script is not null ? "script" : "harness";

            if (
                !TryReadWorkspaceRelativePath(
                    workItem.Metadata,
                    out var workspaceRelativePath,
                    out var workspaceError
                )
            )
            {
                await Fail(
                        bus,
                        command,
                        actor,
                        workspaceError!,
                        runToken,
                        expectedItemStatus: TrackedWorkItemStatuses.Claimed
                    )
                    .ConfigureAwait(false);
                accepts.MarkConcluded(command.WorkItemId, command.RunId);
                return;
            }

            var workspace = workspaceRelativePath is not null
                ? EnsureSharedWorkspace(opts.WorkingDirectory, workspaceRelativePath)
                : PrepareWorkspace(opts.WorkingDirectory, command.RunId);

            string? processExecutable;
            IReadOnlyList<string> processArguments;
            string startReason;
            string metadataReason;
            JsonObject runMetadata;
            // Scripts keep artifacts on the workspace bind; harness uses /agent/output staging.
            string artifactRoot;

            var hostRoot = string.IsNullOrWhiteSpace(dockerOptions.Value.HostWorkspaceRoot)
                ? opts.WorkingDirectory
                : dockerOptions.Value.HostWorkspaceRoot;
            var hostWorkspace = Path.Combine(
                hostRoot,
                workspaceRelativePath ?? command.RunId.ToString("D")
            );

            var spec = new JsonObject
            {
                ["workItemId"] = command.WorkItemId.ToString("D"),
                ["runId"] = command.RunId.ToString("D"),
                ["data"] = workItem.Data.DeepClone(),
                ["metadata"] = workItem.Metadata.DeepClone(),
            };
            var specJson = spec.ToJsonString(new JsonSerializerOptions { WriteIndented = true });

            if (script is not null)
            {
                if (string.IsNullOrWhiteSpace(script.Body))
                {
                    await Fail(
                            bus,
                            command,
                            actor,
                            CannotStartReason(
                                style,
                                asked: "image 'bifrost/node' with script body",
                                found: "body is missing",
                                runtime: null
                            ),
                            runToken,
                            expectedItemStatus: TrackedWorkItemStatuses.Claimed
                        )
                        .ConfigureAwait(false);
                    accepts.MarkConcluded(command.WorkItemId, command.RunId);
                    return;
                }

                var image = string.IsNullOrWhiteSpace(script.Image)
                    ? BifrostNodeImage
                    : script.Image.Trim();
                if (image != BifrostNodeImage)
                {
                    await Fail(
                            bus,
                            command,
                            actor,
                            CannotStartReason(
                                style,
                                asked: $"image '{image}' with script body",
                                found: $"image '{image}' is not supported; expected '{BifrostNodeImage}'",
                                runtime: null
                            ),
                            runToken,
                            expectedItemStatus: TrackedWorkItemStatuses.Claimed
                        )
                        .ConfigureAwait(false);
                    accepts.MarkConcluded(command.WorkItemId, command.RunId);
                    return;
                }

                var skillPlaceError = await PlaceSkills(
                        bus,
                        skills,
                        workItem.Data,
                        workspace,
                        runToken
                    )
                    .ConfigureAwait(false);
                if (skillPlaceError is not null)
                {
                    await Fail(
                            bus,
                            command,
                            actor,
                            skillPlaceError,
                            runToken,
                            expectedItemStatus: TrackedWorkItemStatuses.Claimed
                        )
                        .ConfigureAwait(false);
                    accepts.MarkConcluded(command.WorkItemId, command.RunId);
                    return;
                }

                await File.WriteAllTextAsync(
                        Path.Combine(workspace, "run-spec.json"),
                        specJson,
                        runToken
                    )
                    .ConfigureAwait(false);

                await File.WriteAllTextAsync(
                        Path.Combine(workspace, "body.mjs"),
                        script.Body,
                        runToken
                    )
                    .ConfigureAwait(false);

                var dockerArgs = BuildNodeContainerArgs(
                    command.RunId,
                    hostWorkspace,
                    opts.Environment,
                    harnessEntrypoint: false
                );

                try
                {
                    AppendScriptSshMounts(
                        dockerArgs,
                        dockerOptions.Value.Ssh,
                        workspace,
                        hostWorkspace
                    );
                }
                catch (Exception ex)
                {
                    await Fail(
                            bus,
                            command,
                            actor,
                            CannotStartReason(
                                style,
                                asked: "SSH keys for script container",
                                found: ex.Message,
                                runtime: null
                            ),
                            runToken,
                            expectedItemStatus: TrackedWorkItemStatuses.Claimed
                        )
                        .ConfigureAwait(false);
                    accepts.MarkConcluded(command.WorkItemId, command.RunId);
                    return;
                }

                secretsBroker = await SecretSocketBroker
                    .Start(command.RunId, bus, runToken)
                    .ConfigureAwait(false);
                AppendSecretsContainerMounts(dockerArgs, secretsBroker.HostDirectory);

                dockerArgs.Add(image);

                processExecutable = "docker";
                processArguments = dockerArgs;
                startReason = "script started";
                metadataReason = "record script image and workspace";
                artifactRoot = workspace;
                runMetadata = new JsonObject
                {
                    ["image"] = image,
                    ["workspace"] = workspace,
                    ["hostWorkspace"] = hostWorkspace,
                    ["specFingerprint"] = Fingerprint(workItem.Data),
                };
            }
            else
            {
                var inputHost = CreateIoStagingDirectory("input");
                var outputHost = CreateIoStagingDirectory("output");

                var skillPlaceError = await PlaceSkills(
                        bus,
                        skills,
                        workItem.Data,
                        inputHost,
                        runToken
                    )
                    .ConfigureAwait(false);
                if (skillPlaceError is not null)
                {
                    await Fail(
                            bus,
                            command,
                            actor,
                            skillPlaceError,
                            runToken,
                            expectedItemStatus: TrackedWorkItemStatuses.Claimed
                        )
                        .ConfigureAwait(false);
                    accepts.MarkConcluded(command.WorkItemId, command.RunId);
                    return;
                }

                await File.WriteAllTextAsync(
                        Path.Combine(inputHost, "run-spec.json"),
                        specJson,
                        runToken
                    )
                    .ConfigureAwait(false);

                var dockerArgs = BuildHarnessContainerArgs(
                    command.RunId,
                    hostWorkspace,
                    inputHost,
                    outputHost,
                    opts.Environment
                );
                secretsBroker = await SecretSocketBroker
                    .Start(command.RunId, bus, runToken)
                    .ConfigureAwait(false);
                AppendSecretsContainerMounts(dockerArgs, secretsBroker.HostDirectory);

                dockerArgs.Add(BifrostNodeImage);
                dockerArgs.Add("/opt/bifrost/run-harness.mjs");

                processExecutable = "docker";
                processArguments = dockerArgs;
                startReason = "harness started";
                metadataReason = "record harness image and workspace";
                artifactRoot = outputHost;
                runMetadata = new JsonObject
                {
                    ["image"] = BifrostNodeImage,
                    ["harness"] = opts.Identity,
                    ["workspace"] = workspace,
                    ["hostWorkspace"] = hostWorkspace,
                    ["specFingerprint"] = Fingerprint(workItem.Data),
                };
            }

            await bus.Request<StartTrackedWorkItemApi.Command, Unit>(
                    new StartTrackedWorkItemApi.Command
                    {
                        Id = command.WorkItemId,
                        RunId = command.RunId,
                        Actor = actor,
                        Reason = startReason,
                        Expected = new JsonObject { ["status"] = TrackedWorkItemStatuses.Claimed },
                    },
                    runToken
                )
                .ConfigureAwait(false);

            await bus.Publish(
                    new ReplaceRunMetadataApi.Command
                    {
                        Id = command.RunId,
                        Actor = actor,
                        Reason = metadataReason,
                        Metadata = runMetadata,
                    },
                    runToken
                )
                .ConfigureAwait(false);

            if (!await StillHeld(bus, identity.Id, command).ConfigureAwait(false))
            {
                accepts.MarkConcluded(command.WorkItemId, command.RunId);
                return;
            }

            executionLogs.RegisterRun(
                command.RunId,
                command.WorkItemId,
                new ExecutionLogPaths(
                    Path.Combine(workspace, HarnessProcessRunner.StdoutLogFileName),
                    Path.Combine(workspace, HarnessProcessRunner.StderrLogFileName),
                    Path.Combine(artifactRoot, "transcripts")
                )
            );

            try
            {
                var result = await runner
                    .Run(
                        workspace,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["BIFROST_WORK_ITEM_ID"] = command.WorkItemId.ToString("D"),
                            ["BIFROST_RUN_ID"] = command.RunId.ToString("D"),
                        },
                        runToken,
                        processExecutable,
                        processArguments
                    )
                    .ConfigureAwait(false);

                if (!await StillHeld(bus, identity.Id, command).ConfigureAwait(false))
                {
                    accepts.MarkConcluded(command.WorkItemId, command.RunId);
                    return;
                }

                if (!await RunStillOpen(bus, command).ConfigureAwait(false))
                {
                    accepts.MarkConcluded(command.WorkItemId, command.RunId);
                    return;
                }

                await ReportOutcome(
                        bus,
                        command,
                        actor,
                        result,
                        style,
                        script,
                        opts,
                        artifactRoot,
                        workItem.Data,
                        runToken
                    )
                    .ConfigureAwait(false);
                accepts.MarkConcluded(command.WorkItemId, command.RunId);
            }
            finally
            {
                executionLogs.CompleteRun(command.RunId);
            }
        }
        catch (OperationCanceledException)
            when (runToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
        {
            accepts.MarkConcluded(command.WorkItemId, command.RunId);
        }
        catch
        {
            throw;
        }
        finally
        {
            if (secretsBroker is not null)
            {
                await secretsBroker.Dispose().ConfigureAwait(false);
            }
        }
    }

    enum RecoveryAction
    {
        Skip,
        FailInterrupted,
        ResumeAsFirstAttempt,
    }

    static async Task<RecoveryAction> DecideRecovery(
        IBifrostBus bus,
        Guid workerId,
        ExecuteHarness command
    )
    {
        if (!await RunStillOpen(bus, command).ConfigureAwait(false))
        {
            return RecoveryAction.Skip;
        }

        GetTrackedWorkItemApi.Response item;
        try
        {
            item = await bus.Request<GetTrackedWorkItemApi.Query, GetTrackedWorkItemApi.Response>(
                    new GetTrackedWorkItemApi.Query { Id = command.WorkItemId }
                )
                .ConfigureAwait(false);
        }
        catch (BusException)
        {
            throw;
        }

        if (item.HolderId != workerId)
        {
            return RecoveryAction.Skip;
        }

        return item.Status switch
        {
            TrackedWorkItemStatuses.Claimed => RecoveryAction.ResumeAsFirstAttempt,
            TrackedWorkItemStatuses.Running => RecoveryAction.FailInterrupted,
            _ => RecoveryAction.Skip,
        };
    }

    sealed record ScriptWorkload(string Image, string Body);

    static ScriptWorkload? TryReadScriptWorkload(JsonNode data)
    {
        if (data is not JsonObject root)
        {
            return null;
        }

        if (
            !root.TryGetPropertyValue("node", out var nodeNode)
            || nodeNode is not JsonObject node
        )
        {
            return null;
        }

        if (
            !node.TryGetPropertyValue("style", out var styleNode)
            || styleNode is null
            || styleNode.GetValueKind() != JsonValueKind.String
            || !string.Equals(
                styleNode.GetValue<string>(),
                "script",
                StringComparison.OrdinalIgnoreCase
            )
        )
        {
            return null;
        }

        if (
            !node.TryGetPropertyValue("spec", out var specNode)
            || specNode is not JsonObject spec
        )
        {
            return new ScriptWorkload(BifrostNodeImage, "");
        }

        var image =
            spec.TryGetPropertyValue("image", out var imageNode)
            && imageNode is not null
            && imageNode.GetValueKind() == JsonValueKind.String
                ? imageNode.GetValue<string>()
                : BifrostNodeImage;

        var body =
            spec.TryGetPropertyValue("body", out var bodyNode)
            && bodyNode is not null
            && bodyNode.GetValueKind() == JsonValueKind.String
                ? bodyNode.GetValue<string>()
                : "";

        return new ScriptWorkload(image, body);
    }

    static async Task<string?> PlaceSkills(
        IBifrostBus bus,
        ISkillDocumentCache skills,
        JsonNode data,
        string workspace,
        CancellationToken cancellationToken
    )
    {
        SkillRef? primaryRef;
        IReadOnlyList<SkillRef> supportingRefs;
        try
        {
            primaryRef = SkillRefReader.ReadPrimarySkillFromNodeSpec(data);
            supportingRefs = SkillRefReader.ReadFromNodeSpec(data);
        }
        catch (Exception ex)
        {
            return $"failed to place skill documents: {ex.Message}";
        }

        // The primary skill is resolved first so its document is documents[0] when present.
        var refs = new List<SkillRef>(supportingRefs.Count + 1);
        if (primaryRef is { } primary)
        {
            refs.Add(primary);
        }
        refs.AddRange(supportingRefs);

        var documents = new List<SkillDocument>(refs.Count);
        foreach (var skillRef in refs)
        {
            try
            {
                documents.Add(
                    await skills.Get(skillRef, bus, cancellationToken).ConfigureAwait(false)
                );
            }
            catch (Exception ex)
            {
                var versionPart = skillRef.SkillVersionId is { } v
                    ? $" version '{v:D}'"
                    : "";
                return $"failed to place skill documents: capability '{skillRef.CapabilityId:D}'{versionPart}: {ex.Message}";
            }
        }

        var versionByCapability = new Dictionary<Guid, Guid>();
        foreach (var document in documents)
        {
            if (
                versionByCapability.TryGetValue(document.CapabilityId, out var existing)
                && existing != document.VersionId
            )
            {
                return $"failed to place skill documents: capability '{document.CapabilityId:D}' has conflicting skill versions '{existing:D}' and '{document.VersionId:D}'";
            }

            versionByCapability[document.CapabilityId] = document.VersionId;
        }

        // The primary skill is the node's main prompt and lives apart from supporting skills.
        // Supporting entries for the same capability are already covered by the primary write.
        SkillDocument? primaryDocument = primaryRef is null ? null : documents[0];
        if (primaryDocument is { } primaryDoc)
        {
            var primaryError = await WriteSkillDocument(
                    Path.Combine(workspace, "primary"),
                    primaryDoc,
                    cancellationToken
                )
                .ConfigureAwait(false);
            if (primaryError is not null)
            {
                return primaryError;
            }
        }

        foreach (var document in documents)
        {
            if (primaryDocument is { } p && p.CapabilityId == document.CapabilityId)
            {
                continue;
            }

            var dir = Path.Combine(workspace, "skills", document.CapabilityId.ToString("D"));
            var error = await WriteSkillDocument(dir, document, cancellationToken)
                .ConfigureAwait(false);
            if (error is not null)
            {
                return error;
            }
        }

        return null;
    }

    static async Task<string?> WriteSkillDocument(
        string dir,
        SkillDocument document,
        CancellationToken cancellationToken
    )
    {
        try
        {
            Directory.CreateDirectory(dir);
            await File.WriteAllTextAsync(
                    Path.Combine(dir, "SKILL.md"),
                    document.Markdown,
                    cancellationToken
                )
                .ConfigureAwait(false);
            return null;
        }
        catch (Exception ex)
        {
            return $"failed to place skill documents: could not write skill '{document.CapabilityId:D}': {ex.Message}";
        }
    }

    static bool TryReadWorkspaceRelativePath(
        JsonObject? metadata,
        out string? relativePath,
        out string? error
    )
    {
        relativePath = null;
        error = null;

        if (
            metadata is null
            || !metadata.TryGetPropertyValue("workspace", out var node)
            || node is null
            || node.GetValueKind() == JsonValueKind.Null
        )
        {
            return true;
        }

        if (node.GetValueKind() != JsonValueKind.String)
        {
            error = "invalid workspace metadata: expected a non-empty relative path string";
            return false;
        }

        var raw = node.GetValue<string>().Trim();
        if (string.IsNullOrEmpty(raw))
        {
            error = "invalid workspace metadata: expected a non-empty relative path string";
            return false;
        }

        if (Path.IsPathRooted(raw))
        {
            error = $"invalid workspace metadata '{raw}': must be a relative path";
            return false;
        }

        var segments = raw.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0 || segments.Any(s => s is "." or ".."))
        {
            error = $"invalid workspace metadata '{raw}': path traversal is not allowed";
            return false;
        }

        relativePath = Path.Combine(segments);
        return true;
    }

    internal static List<string> BuildNodeContainerArgs(
        Guid runId,
        string hostWorkspace,
        IReadOnlyDictionary<string, string> harnessEnvironment,
        bool harnessEntrypoint
    )
    {
        List<string> dockerArgs =
        [
            "run",
            "--rm",
            "--name",
            DockerContainerName.ForRun(runId),
            "-v",
            $"{hostWorkspace}:/workspace",
            "-w",
            "/workspace",
            "-e",
            "BIFROST_WORKSPACE=/workspace",
            "-e",
            "BIFROST_AGENT_ROOT=/opt/bifrost/agent",
        ];

        foreach (var (key, value) in harnessEnvironment)
        {
            if (string.IsNullOrWhiteSpace(key))
            {
                continue;
            }

            dockerArgs.Add("-e");
            dockerArgs.Add($"{key}={value}");
        }

        if (harnessEntrypoint)
        {
            dockerArgs.Add("--entrypoint");
            dockerArgs.Add("node");
        }

        return dockerArgs;
    }

    internal static List<string> BuildHarnessContainerArgs(
        Guid runId,
        string hostWorkspace,
        string inputHost,
        string outputHost,
        IReadOnlyDictionary<string, string> harnessEnvironment
    )
    {
        var dockerArgs = BuildNodeContainerArgs(
            runId,
            hostWorkspace,
            harnessEnvironment,
            harnessEntrypoint: true
        );
        dockerArgs.Add("-v");
        dockerArgs.Add($"{inputHost}:{ContainerInput}:ro");
        dockerArgs.Add("-v");
        dockerArgs.Add($"{outputHost}:{ContainerOutput}");
        dockerArgs.Add("-e");
        dockerArgs.Add($"BIFROST_INPUT={ContainerInput}");
        dockerArgs.Add("-e");
        dockerArgs.Add($"BIFROST_OUTPUT={ContainerOutput}");
        return dockerArgs;
    }

    static string CreateIoStagingDirectory(string kind)
    {
        return Directory.CreateTempSubdirectory($"bifrost-{kind}-").FullName;
    }

    internal static void AppendSecretsContainerMounts(List<string> dockerArgs, string hostDirectory)
    {
        dockerArgs.Add("-v");
        dockerArgs.Add($"{hostDirectory}:{SecretSocketBroker.ContainerMountPath}");
        dockerArgs.Add("-e");
        dockerArgs.Add($"BIFROST_SECRETS_SOCKET={SecretSocketBroker.ContainerSocketPath}");
    }

    internal static void AppendScriptSshMounts(
        List<string> dockerArgs,
        DockerSshOptions ssh,
        string workspace,
        string hostWorkspace
    )
    {
        var keys = ssh.Keys.Where(static k => !string.IsNullOrWhiteSpace(k))
            .Select(static k => k.Trim())
            .ToArray();
        if (keys.Length == 0)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(ssh.HostDirectory))
        {
            throw new InvalidOperationException(
                "Bifrost:Docker:Ssh:HostDirectory is required when Keys are configured"
            );
        }

        var hostDirectory = ssh.HostDirectory.Trim();
        foreach (var key in keys)
        {
            if (
                key.Contains('/', StringComparison.Ordinal)
                || key.Contains('\\', StringComparison.Ordinal)
                || key is "." or ".."
            )
            {
                throw new InvalidOperationException(
                    $"SSH key name '{key}' must be a plain filename under HostDirectory"
                );
            }

            var hostKeyPath = Path.Combine(hostDirectory, key);
            if (!File.Exists(hostKeyPath))
            {
                throw new InvalidOperationException($"SSH key '{hostKeyPath}' was not found");
            }

            dockerArgs.Add("-v");
            dockerArgs.Add($"{hostKeyPath}:/root/.ssh/{key}:ro");
        }

        var configText = string.IsNullOrWhiteSpace(ssh.Config)
            ? ""
            : ssh.Config.Replace("\r\n", "\n", StringComparison.Ordinal);
        var writtenConfig = EnsureSshConfigDefaults(configText);
        // Write under the worker workspace; nested docker -v uses the same path (Sysbox DinD).
        var configWorkspacePath = Path.Combine(workspace, ".bifrost", "ssh", "config");
        var configMountPath = Path.Combine(hostWorkspace, ".bifrost", "ssh", "config");
        Directory.CreateDirectory(Path.GetDirectoryName(configWorkspacePath)!);
        File.WriteAllText(configWorkspacePath, writtenConfig);
        // OpenSSH rejects a config that is group/world-writable.
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(
                configWorkspacePath,
                UnixFileMode.UserRead | UnixFileMode.UserWrite
            );
        }
        dockerArgs.Add("-v");
        dockerArgs.Add($"{configMountPath}:/root/.ssh/config:ro");
    }

    static string EnsureSshConfigDefaults(string config)
    {
        var needsKnownHosts = !config.Contains(
            "UserKnownHostsFile",
            StringComparison.OrdinalIgnoreCase
        );
        var needsStrictHostKey = !config.Contains(
            "StrictHostKeyChecking",
            StringComparison.OrdinalIgnoreCase
        );
        if (!needsKnownHosts && !needsStrictHostKey)
        {
            return config.Length == 0 ? "\n" : config;
        }

        var preamble = new StringBuilder();
        if (needsKnownHosts)
        {
            preamble.AppendLine("UserKnownHostsFile /root/.ssh/known_hosts");
        }

        if (needsStrictHostKey)
        {
            preamble.AppendLine("StrictHostKeyChecking accept-new");
        }

        if (config.Length == 0)
        {
            return preamble.ToString();
        }

        preamble.AppendLine();
        preamble.Append(config);
        if (!config.EndsWith('\n'))
        {
            preamble.AppendLine();
        }

        return preamble.ToString();
    }

    static string EnsureSharedWorkspace(string baseDirectory, string relativePath)
    {
        var root = Path.GetFullPath(
            string.IsNullOrWhiteSpace(baseDirectory) ? "workspaces" : baseDirectory
        );
        var workspace = Path.GetFullPath(Path.Combine(root, relativePath));
        Directory.CreateDirectory(workspace);

        DeleteFileIfExists(Path.Combine(workspace, OutputPortValidation.OutputsFileName));
        DeleteFileIfExists(Path.Combine(workspace, "body.mjs"));
        DeleteDirectoryIfExists(Path.Combine(workspace, "primary"));
        DeleteDirectoryIfExists(Path.Combine(workspace, "skills"));

        return workspace;
    }

    static void DeleteFileIfExists(string path)
    {
        if (File.Exists(path))
        {
            File.Delete(path);
        }
    }

    static void DeleteDirectoryIfExists(string path)
    {
        if (Directory.Exists(path))
        {
            Directory.Delete(path, recursive: true);
        }
    }

    static string PrepareWorkspace(string baseDirectory, Guid runId)
    {
        var root = string.IsNullOrWhiteSpace(baseDirectory) ? "workspaces" : baseDirectory;
        var workspace = Path.GetFullPath(Path.Combine(root, runId.ToString("D")));
        if (Directory.Exists(workspace))
        {
            Directory.Delete(workspace, recursive: true);
        }

        Directory.CreateDirectory(workspace);
        return workspace;
    }

    static async Task ReportOutcome(
        IBifrostBus bus,
        ExecuteHarness command,
        string actor,
        HarnessProcessResult result,
        string style,
        ScriptWorkload? script,
        HarnessHostOptions opts,
        string artifactRoot,
        JsonNode issuedData,
        CancellationToken cancellationToken
    )
    {
        await RecordExecution(bus, command, actor, style, result, artifactRoot, cancellationToken)
            .ConfigureAwait(false);

        if (result.TimedOut)
        {
            await Fail(
                    bus,
                    command,
                    actor,
                    result.StartError
                        ?? "execution exceeded the configured ceiling",
                    cancellationToken
                )
                .ConfigureAwait(false);
            return;
        }

        if (!result.Started)
        {
            var asked =
                style == "script"
                    ? $"image '{script?.Image ?? BifrostNodeImage}' with script body"
                    : $"image '{BifrostNodeImage}' harness entrypoint";
            await Fail(
                    bus,
                    command,
                    actor,
                    CannotStartReason(
                        style,
                        asked,
                        found: "process did not start",
                        runtime: result.StartError
                    ),
                    cancellationToken
                )
                .ConfigureAwait(false);
            return;
        }

        if (result.ExitCode is null)
        {
            await Fail(
                    bus,
                    command,
                    actor,
                    CannotStartReason(
                        style,
                        asked: $"image '{script?.Image ?? BifrostNodeImage}'",
                        found: "process ended without a clean exit",
                        runtime: result.StartError
                    ),
                    cancellationToken
                )
                .ConfigureAwait(false);
            return;
        }

        if (result.ExitCode != 0)
        {
            await Fail(
                    bus,
                    command,
                    actor,
                    $"{style} exited {result.ExitCode}",
                    cancellationToken
                )
                .ConfigureAwait(false);
            return;
        }

        var ports = OutputPortValidation.ReadPortsFromIssuedData(issuedData);
        var outputsPath = Path.Combine(artifactRoot, OutputPortValidation.OutputsFileName);
        JsonNode? returned = null;
        if (File.Exists(outputsPath))
        {
            try
            {
                var text = await File.ReadAllTextAsync(outputsPath, cancellationToken)
                    .ConfigureAwait(false);
                returned = string.IsNullOrWhiteSpace(text) ? null : JsonNode.Parse(text);
            }
            catch (Exception ex)
            {
                await Fail(
                        bus,
                        command,
                        actor,
                        $"{style} exited 0 but outputs.json could not be read: {ex.Message}",
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                return;
            }
        }
        else if (ports.Count > 0)
        {
            var first = ports[0].Name;
            await Fail(
                    bus,
                    command,
                    actor,
                    $"output port '{first}' was not filled by the return",
                    cancellationToken
                )
                .ConfigureAwait(false);
            return;
        }

        if (
            !OutputPortValidation.TryMapAndValidate(
                returned,
                ports,
                out var mapped,
                out var portFailure
            )
        )
        {
            await Fail(bus, command, actor, portFailure ?? "output ports were not satisfied", cancellationToken)
                .ConfigureAwait(false);
            return;
        }

        if (ports.Count > 0)
        {
            var succeededData = OutputPortValidation.BuildSucceededData(issuedData, mapped);
            try
            {
                await bus.Request<ReplaceWorkItemDataApi.Command, Unit>(
                        new ReplaceWorkItemDataApi.Command
                        {
                            Id = command.WorkItemId,
                            Data = succeededData,
                            Actor = actor,
                            Reason = "record node execution return",
                            Expected = new JsonObject { ["data"] = issuedData.DeepClone() },
                        },
                        cancellationToken
                    )
                    .ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                await Fail(
                        bus,
                        command,
                        actor,
                        $"failed to record node execution return: {ex.Message}",
                        cancellationToken
                    )
                    .ConfigureAwait(false);
                return;
            }
        }

        await bus.Publish(
                new SucceedRunApi.Command
                {
                    Id = command.RunId,
                    Actor = actor,
                    Reason = $"{style} exited 0",
                    Expected = new JsonObject { ["outcome"] = null },
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        await bus.Publish(
                new SucceedTrackedWorkItemApi.Command
                {
                    Id = command.WorkItemId,
                    RunId = command.RunId,
                    Actor = actor,
                    Reason = $"{style} exited 0",
                    Expected = new JsonObject { ["status"] = TrackedWorkItemStatuses.Running },
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    static string CannotStartReason(
        string style,
        string asked,
        string found,
        string? runtime
    )
    {
        var reason = $"{style} failed to start: asked {asked}; found {found}";
        if (!string.IsNullOrWhiteSpace(runtime))
        {
            reason = $"{reason}; runtime: {runtime}";
        }

        return reason;
    }

    static async Task RecordExecution(
        IBifrostBus bus,
        ExecuteHarness command,
        string actor,
        string style,
        HarnessProcessResult result,
        string artifactRoot,
        CancellationToken cancellationToken
    )
    {
        var (transcript, truncated) = await TryReadTranscript(artifactRoot, cancellationToken)
            .ConfigureAwait(false);
        var execution = new JsonObject
        {
            ["style"] = style,
            ["exitCode"] = result.ExitCode,
            ["stdout"] = result.StandardOutput,
            ["stderr"] = result.StandardError,
            ["transcriptTruncated"] = truncated,
        };
        if (transcript is not null)
        {
            execution["transcript"] = transcript;
        }

        try
        {
            await bus.Request<ReplaceRunDataApi.Command, Unit>(
                    new ReplaceRunDataApi.Command
                    {
                        Id = command.RunId,
                        Actor = actor,
                        Reason = "record execution logs",
                        Data = new JsonObject { ["execution"] = execution },
                        Expected = new JsonObject { ["outcome"] = null },
                    },
                    cancellationToken
                )
                .ConfigureAwait(false);
        }
        catch
        {
            // Prefer reporting the run outcome over blocking when log persistence fails.
        }
    }

    static async Task<(string? Text, bool Truncated)> TryReadTranscript(
        string artifactRoot,
        CancellationToken cancellationToken
    )
    {
        var transcriptsDir = Path.Combine(artifactRoot, "transcripts");
        if (!Directory.Exists(transcriptsDir))
        {
            return (null, false);
        }

        string? latest = null;
        DateTime latestWrite = DateTime.MinValue;
        foreach (var path in Directory.EnumerateFiles(transcriptsDir, "*.jsonl"))
        {
            var write = File.GetLastWriteTimeUtc(path);
            if (latest is null || write >= latestWrite)
            {
                latest = path;
                latestWrite = write;
            }
        }

        if (latest is null)
        {
            return (null, false);
        }

        await using var stream = new FileStream(
            latest,
            FileMode.Open,
            FileAccess.Read,
            FileShare.ReadWrite
        );
        var maxBytes = TranscriptByteCap;
        var buffer = new byte[maxBytes + 1];
        var read = await stream
            .ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)
            .ConfigureAwait(false);
        if (read == 0)
        {
            return ("", false);
        }

        var truncated = read > maxBytes;
        var textBytes = truncated ? maxBytes : read;
        var text = Encoding.UTF8.GetString(buffer, 0, textBytes);
        return (text, truncated);
    }

    static async Task Fail(
        IBifrostBus bus,
        ExecuteHarness command,
        string actor,
        string reason,
        CancellationToken cancellationToken,
        string expectedItemStatus = TrackedWorkItemStatuses.Running
    )
    {
        await bus.Publish(
                new FailRunApi.Command
                {
                    Id = command.RunId,
                    Actor = actor,
                    Reason = reason,
                    Expected = new JsonObject { ["outcome"] = null },
                },
                cancellationToken
            )
            .ConfigureAwait(false);
        await bus.Publish(
                new FailTrackedWorkItemApi.Command
                {
                    Id = command.WorkItemId,
                    RunId = command.RunId,
                    Actor = actor,
                    Reason = reason,
                    Expected = new JsonObject { ["status"] = expectedItemStatus },
                },
                cancellationToken
            )
            .ConfigureAwait(false);
    }

    static async Task<bool> StillHeld(IBifrostBus bus, Guid workerId, ExecuteHarness command)
    {
        var item = await bus.Request<GetTrackedWorkItemApi.Query, GetTrackedWorkItemApi.Response>(
                new GetTrackedWorkItemApi.Query { Id = command.WorkItemId }
            )
            .ConfigureAwait(false);

        return item.HolderId == workerId
            && item.Status
                is TrackedWorkItemStatuses.Claimed
                    or TrackedWorkItemStatuses.Running;
    }

    static async Task<bool> RunStillOpen(IBifrostBus bus, ExecuteHarness command)
    {
        var run = await bus.Request<GetRunApi.Query, GetRunApi.Response>(
                new GetRunApi.Query { Id = command.RunId }
            )
            .ConfigureAwait(false);

        return run.WorkItemId == command.WorkItemId && run.Outcome is null;
    }

    static string Fingerprint(JsonNode data)
    {
        var bytes = Encoding.UTF8.GetBytes(data.ToJsonString());
        var hash = SHA256.HashData(bytes);
        return Convert.ToHexString(hash)[..16].ToLowerInvariant();
    }
}
