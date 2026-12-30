using System.Text.Json.Nodes;
using Orchestraion.MessageBus;
using Orchestraion.Orchestrator.Contracts;
using Orchestraion.Rpc;
using Orchestraion.Skills.Contracts;
using Orchestraion.WorkerNode;
using Orchestraion.WorkItems.Contracts;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Orchestraion.Tests.WorkerNode;

public class ExecuteHarnessTests
{
    [Fact]
    public async Task exit_zero_publishes_succeed_run_and_item()
    {
        var ctx = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        ctx.Bus.Requests.OfType<StartTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
        var logs = ctx.Bus.Requests.OfType<ReplaceRunDataApi.Command>().ShouldHaveSingleItem();
        logs.Data!["execution"]!["style"]!.GetValue<string>().ShouldBe("harness");
        logs.Data!["execution"]!["exitCode"]!.GetValue<int>().ShouldBe(0);
        ctx.Bus.Published.OfType<SucceedRunApi.Command>().ShouldHaveSingleItem();
        ctx.Bus.Published.OfType<SucceedTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
        ctx.Accepts.GetState(ctx.Command.WorkItemId, ctx.Command.RunId)
            .ShouldBe(HarnessAcceptState.Concluded);

        ctx.Runner.LastExecutable.ShouldBe("docker");
        ctx.Runner.LastArguments.ShouldNotBeNull();
        ctx.Runner.LastArguments.ShouldContain("orchestraion/node");
        ctx.Runner.LastArguments.ShouldContain("--entrypoint");
        ctx.Runner.LastArguments.ShouldContain("node");
        ctx.Runner.LastArguments.ShouldContain("/opt/orchestraion/run-harness.mjs");
        ctx.Runner.LastArguments.ShouldContain("ORCHESTRAION_WORKSPACE=/workspace");
        ctx.Runner.LastArguments.ShouldContain("ORCHESTRAION_AGENT_ROOT=/opt/orchestraion/agent");
        ctx.Runner.LastArguments.ShouldContain("ORCHESTRAION_INPUT=/agent/input");
        ctx.Runner.LastArguments.ShouldContain("ORCHESTRAION_OUTPUT=/agent/output");
        var inputHost = VolumeHost(ctx.Runner.LastArguments, "/agent/input");
        var outputHost = VolumeHost(ctx.Runner.LastArguments, "/agent/output");
        inputHost.ShouldNotBeNull();
        outputHost.ShouldNotBeNull();
        ctx.Runner.LastArguments.ShouldContain($"{inputHost}:/agent/input:ro");
        ctx.Runner.LastArguments.ShouldContain($"{outputHost}:/agent/output");
        HasWorkdir(ctx.Runner.LastArguments, "/workspace").ShouldBeTrue();
        AssertSecretsMount(ctx.Runner.LastArguments);
        ctx.Runner.LastArguments.ShouldNotContain(a =>
            a.Contains("/root/.ssh/", StringComparison.Ordinal)
        );

        var meta = ctx.Bus.Published.OfType<ReplaceRunMetadataApi.Command>().ShouldHaveSingleItem();
        meta.Metadata!["image"]!.GetValue<string>().ShouldBe("orchestraion/node");
        meta.Metadata!["hostWorkspace"]!
            .GetValue<string>()
            .ShouldBe(
                Path.Combine(ctx.Options.Value.WorkingDirectory, ctx.Command.RunId.ToString("D"))
            );
    }

    [Fact]
    public async Task harness_node_forwards_harness_environment_into_container()
    {
        var ctx = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        var harnessOptions = Options.Create(
            new HarnessHostOptions
            {
                Identity = "test-harness",
                WorkingDirectory = Path.Combine(Path.GetTempPath(), $"ws-{Guid.NewGuid():N}"),
                Environment =
                {
                    ["ORCHESTRAION_HARNESS_MODE"] = "passthrough",
                    ["ORCHESTRAION_AI_API_KEY"] = "test-key",
                },
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            harnessOptions,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        ctx.Runner.LastArguments.ShouldNotBeNull();
        ctx.Runner.LastArguments.ShouldContain("ORCHESTRAION_HARNESS_MODE=passthrough");
        ctx.Runner.LastArguments.ShouldContain("ORCHESTRAION_AI_API_KEY=test-key");
    }

    [Fact]
    public async Task exit_nonzero_records_stderr_then_fails_with_exit_code()
    {
        var ctx = Create(
            new HarnessProcessResult
            {
                Started = true,
                ExitCode = 3,
                StandardError = "boom",
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        var logs = ctx.Bus.Requests.OfType<ReplaceRunDataApi.Command>().ShouldHaveSingleItem();
        logs.Data!["execution"]!["stderr"]!.GetValue<string>().ShouldBe("boom");
        logs.Data!["execution"]!["exitCode"]!.GetValue<int>().ShouldBe(3);
        var fail = ctx.Bus.Published.OfType<FailTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
        fail.Reason.ShouldContain("exited 3");
        fail.Reason.ShouldNotContain("boom");
    }

    [Fact]
    public async Task records_transcript_jsonl_from_workspace()
    {
        var ctx = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        ctx.Runner.OnRun = () =>
        {
            var outputHost = VolumeHost(ctx.Runner.LastArguments!, "/agent/output")!;
            var dir = Path.Combine(outputHost, "transcripts");
            Directory.CreateDirectory(dir);
            File.WriteAllText(
                Path.Combine(dir, "session.jsonl"),
                "{\"type\":\"message\",\"role\":\"assistant\",\"content\":\"hi\"}\n"
            );
        };

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        var logs = ctx.Bus.Requests.OfType<ReplaceRunDataApi.Command>().ShouldHaveSingleItem();
        logs.Data!["execution"]!["transcript"]!
            .GetValue<string>()
            .ShouldContain("\"role\":\"assistant\"");
        logs.Data!["execution"]!["transcriptTruncated"]!.GetValue<bool>().ShouldBeFalse();
    }

    [Fact]
    public async Task start_failure_publishes_fail_with_cannot_start_reason()
    {
        var ctx = Create(
            new HarnessProcessResult
            {
                Started = false,
                StartError = "harness failed to start: missing binary",
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        var reason = ctx.Bus.Published.OfType<FailRunApi.Command>().ShouldHaveSingleItem().Reason;
        reason.ShouldContain("harness failed to start");
        reason.ShouldContain("asked");
        reason.ShouldContain("found");
    }

    [Fact]
    public async Task timed_out_fails_naming_ceiling()
    {
        var ctx = Create(
            new HarnessProcessResult
            {
                Started = true,
                TimedOut = true,
                StartError = "execution exceeded the configured ceiling of 1h",
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        ctx.Bus.Published.OfType<FailTrackedWorkItemApi.Command>()
            .ShouldHaveSingleItem()
            .Reason.ShouldContain("ceiling");
    }

    [Fact]
    public async Task claimed_jobs_overlap_before_the_first_run_finishes()
    {
        var identity = new WorkerNodeIdentity { Id = Guid.NewGuid() };
        var db = Path.Combine(Path.GetTempPath(), $"harness-accept-{Guid.NewGuid():N}.db");
        using var accepts = new HarnessAcceptStore(db);
        var options = Options.Create(
            new HarnessHostOptions
            {
                WorkingDirectory = Path.Combine(Path.GetTempPath(), $"ws-{Guid.NewGuid():N}"),
            }
        );

        var first = new ExecuteHarness { WorkItemId = Guid.NewGuid(), RunId = Guid.NewGuid() };
        var second = new ExecuteHarness { WorkItemId = Guid.NewGuid(), RunId = Guid.NewGuid() };
        accepts.TryAccept(first.WorkItemId, first.RunId).ShouldBeTrue();
        accepts.TryAccept(second.WorkItemId, second.RunId).ShouldBeTrue();

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var order = new List<Guid>();
        var runner = new SequencingRunner(gate, order);
        var bus = new RecordingBus(
            identity.Id,
            new Dictionary<Guid, Guid>
            {
                [first.RunId] = first.WorkItemId,
                [second.RunId] = second.WorkItemId,
            }
        );

        var firstTask = ExecuteHarnessHandler.Handle(
            first,
            bus,
            identity,
            accepts,
            new HarnessRunGate(),
            runner,
            new FakeSkillCache(),
            options,
            Options.Create(new DockerHostOptions()),
            new NullExecutionLogBroker(),
            CancellationToken.None
        );
        await WaitUntil(() =>
        {
            lock (order)
            {
                return order.Contains(first.RunId);
            }
        });

        var secondTask = ExecuteHarnessHandler.Handle(
            second,
            bus,
            identity,
            accepts,
            new HarnessRunGate(),
            runner,
            new FakeSkillCache(),
            options,
            Options.Create(new DockerHostOptions()),
            new NullExecutionLogBroker(),
            CancellationToken.None
        );
        await WaitUntil(() =>
        {
            lock (order)
            {
                return order.Contains(first.RunId) && order.Contains(second.RunId);
            }
        });

        gate.SetResult();
        await Task.WhenAll(firstTask, secondTask);
        bus.Requests.OfType<StartTrackedWorkItemApi.Command>().Count().ShouldBe(2);
    }

    [Fact]
    public async Task overlapping_shared_workspace_runs_get_distinct_cleanroom_paths()
    {
        var identity = new WorkerNodeIdentity { Id = Guid.NewGuid() };
        var db = Path.Combine(Path.GetTempPath(), $"harness-accept-{Guid.NewGuid():N}.db");
        using var accepts = new HarnessAcceptStore(db);
        var workingDirectory = Path.Combine(Path.GetTempPath(), $"ws-{Guid.NewGuid():N}");
        var options = Options.Create(new HarnessHostOptions { WorkingDirectory = workingDirectory });
        var dockerOptions = Options.Create(
            new DockerHostOptions { HostWorkspaceRoot = workingDirectory }
        );
        var sharedName = Guid.NewGuid().ToString("D");
        var scriptData = new JsonObject
        {
            ["node"] = new JsonObject
            {
                ["style"] = "script",
                ["spec"] = new JsonObject
                {
                    ["image"] = "orchestraion/node",
                    ["body"] = "export const handler = () => ({ ok: true });",
                },
            },
        };

        var first = new ExecuteHarness { WorkItemId = Guid.NewGuid(), RunId = Guid.NewGuid() };
        var second = new ExecuteHarness { WorkItemId = Guid.NewGuid(), RunId = Guid.NewGuid() };
        accepts.TryAccept(first.WorkItemId, first.RunId).ShouldBeTrue();
        accepts.TryAccept(second.WorkItemId, second.RunId).ShouldBeTrue();

        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var started = new Dictionary<Guid, CapturedRun>();
        var runner = new SequencingRunner(gate, [], started);
        var bus = new RecordingBus(
            identity.Id,
            new Dictionary<Guid, Guid>
            {
                [first.RunId] = first.WorkItemId,
                [second.RunId] = second.WorkItemId,
            }
        );
        bus.SeedWorkItemData(first.WorkItemId, scriptData.DeepClone().AsObject());
        bus.SeedWorkItemData(second.WorkItemId, scriptData.DeepClone().AsObject());
        bus.SeedWorkItemMetadata(first.WorkItemId, new JsonObject { ["workspace"] = sharedName });
        bus.SeedWorkItemMetadata(second.WorkItemId, new JsonObject { ["workspace"] = sharedName });

        var firstTask = ExecuteHarnessHandler.Handle(
            first,
            bus,
            identity,
            accepts,
            new HarnessRunGate(),
            runner,
            new FakeSkillCache(),
            options,
            dockerOptions,
            new NullExecutionLogBroker(),
            CancellationToken.None
        );
        var secondTask = ExecuteHarnessHandler.Handle(
            second,
            bus,
            identity,
            accepts,
            new HarnessRunGate(),
            runner,
            new FakeSkillCache(),
            options,
            dockerOptions,
            new NullExecutionLogBroker(),
            CancellationToken.None
        );

        await WaitUntil(() =>
        {
            lock (started)
            {
                return started.ContainsKey(first.RunId) && started.ContainsKey(second.RunId);
            }
        });

        CapturedRun firstRun;
        CapturedRun secondRun;
        lock (started)
        {
            firstRun = started[first.RunId];
            secondRun = started[second.RunId];
        }

        var sharedWorkspace = Path.Combine(workingDirectory, sharedName);
        VolumeHost(firstRun.Arguments, "/workspace").ShouldBe(sharedWorkspace);
        VolumeHost(secondRun.Arguments, "/workspace").ShouldBe(sharedWorkspace);

        var firstInput = VolumeHost(firstRun.Arguments, "/agent/input")!;
        var secondInput = VolumeHost(secondRun.Arguments, "/agent/input")!;
        var firstOutput = VolumeHost(firstRun.Arguments, "/agent/output")!;
        var secondOutput = VolumeHost(secondRun.Arguments, "/agent/output")!;
        firstInput.ShouldNotBe(secondInput);
        firstOutput.ShouldNotBe(secondOutput);
        firstRun.WorkingDirectory.ShouldBe(firstOutput);
        secondRun.WorkingDirectory.ShouldBe(secondOutput);
        File.Exists(Path.Combine(firstInput, "body.mjs")).ShouldBeTrue();
        File.Exists(Path.Combine(secondInput, "body.mjs")).ShouldBeTrue();
        File.Exists(Path.Combine(sharedWorkspace, "body.mjs")).ShouldBeFalse();

        gate.SetResult();
        await Task.WhenAll(firstTask, secondTask);
        bus.Published.OfType<SucceedTrackedWorkItemApi.Command>().Count().ShouldBe(2);
    }

    [Fact]
    public async Task script_node_writes_body_and_runs_docker_image()
    {
        var ctx = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        var body = "export const handler = () => ({ outVar: 'Hello World!' });";
        ctx.Bus.SeedWorkItemData(
            ctx.Command.WorkItemId,
            new JsonObject
            {
                ["node"] = new JsonObject
                {
                    ["style"] = "script",
                    ["spec"] = new JsonObject
                    {
                        ["image"] = "orchestraion/node",
                        ["body"] = body,
                    },
                },
            }
        );

        var hostRoot = Path.Combine(Path.GetTempPath(), $"host-ws-{Guid.NewGuid():N}");
        var dockerOptions = Options.Create(new DockerHostOptions { HostWorkspaceRoot = hostRoot });

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            dockerOptions,
            new NullExecutionLogBroker(),
            CancellationToken.None
        );

        ctx.Runner.LastExecutable.ShouldBe("docker");
        ctx.Runner.LastArguments.ShouldNotBeNull();
        ctx.Runner.LastArguments![0].ShouldBe("run");
        ctx.Runner.LastArguments.ShouldContain("orchestraion/node");
        ctx.Runner.LastArguments.ShouldContain("--name");
        ctx.Runner.LastArguments.ShouldContain(DockerContainerName.ForRun(ctx.Command.RunId));
        ctx.Runner.LastArguments.ShouldContain($"{hostRoot}/{ctx.Command.RunId:D}:/workspace");
        AssertSecretsMount(ctx.Runner.LastArguments);
        ctx.Runner.LastArguments.ShouldNotContain(a => a.Contains("/root/.ssh/", StringComparison.Ordinal));
        ctx.Runner.LastArguments.ShouldContain("ORCHESTRAION_INPUT=/agent/input");
        ctx.Runner.LastArguments.ShouldContain("ORCHESTRAION_OUTPUT=/agent/output");

        var inputHost = VolumeHost(ctx.Runner.LastArguments, "/agent/input")!;
        var outputHost = VolumeHost(ctx.Runner.LastArguments, "/agent/output")!;
        ctx.Runner.LastWorkingDirectory.ShouldBe(outputHost);
        var bodyPath = Path.Combine(inputHost, "body.mjs");
        (await File.ReadAllTextAsync(bodyPath)).ShouldBe(body);
        File.Exists(Path.Combine(ctx.Runner.LastWorkingDirectory!, "body.mjs")).ShouldBeFalse();
        ctx.Bus.Published.OfType<SucceedTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task script_node_mounts_configured_ssh_keys_into_container_home()
    {
        var ctx = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        var body = "export const handler = () => ({ ok: true });";
        ctx.Bus.SeedWorkItemData(
            ctx.Command.WorkItemId,
            new JsonObject
            {
                ["node"] = new JsonObject
                {
                    ["style"] = "script",
                    ["spec"] = new JsonObject
                    {
                        ["image"] = "orchestraion/node",
                        ["body"] = body,
                    },
                },
            }
        );

        // Same path for working dir and host root mirrors production bind mounts.
        var hostRoot = Path.Combine(Path.GetTempPath(), $"host-ws-{Guid.NewGuid():N}");
        var sshDir = Path.Combine(Path.GetTempPath(), $"ssh-{Guid.NewGuid():N}");
        Directory.CreateDirectory(sshDir);
        var keyPath = Path.Combine(sshDir, "improving");
        await File.WriteAllTextAsync(keyPath, "fake-key\n");

        var harnessOptions = Options.Create(
            new HarnessHostOptions
            {
                Identity = "test-harness",
                WorkingDirectory = hostRoot,
            }
        );
        var dockerOptions = Options.Create(
            new DockerHostOptions
            {
                HostWorkspaceRoot = hostRoot,
                Ssh = new DockerSshOptions
                {
                    HostDirectory = sshDir,
                    Keys = ["improving"],
                    Config = """
                        Host improving
                          HostName ssh.dev.azure.com
                          IdentityFile /root/.ssh/improving
                          IdentitiesOnly yes
                        """,
                },
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            harnessOptions,
            dockerOptions,
            new NullExecutionLogBroker(),
            CancellationToken.None
        );

        var inputHost = VolumeHost(ctx.Runner.LastArguments!, "/agent/input")!;
        var configHostPath = Path.Combine(inputHost, "ssh", "config");
        File.Exists(configHostPath).ShouldBeTrue();
        var writtenConfig = await File.ReadAllTextAsync(configHostPath);
        writtenConfig.ShouldContain("UserKnownHostsFile /root/.ssh/known_hosts");
        writtenConfig.ShouldContain("StrictHostKeyChecking accept-new");
        writtenConfig.ShouldContain("Host improving");
        File.Exists(Path.Combine(hostRoot, ctx.Command.RunId.ToString("D"), ".orchestraion", "ssh", "config"))
            .ShouldBeFalse();

        ctx.Runner.LastArguments.ShouldNotBeNull();
        ctx.Runner.LastArguments.ShouldContain($"{keyPath}:/root/.ssh/improving:ro");
        ctx.Runner.LastArguments.ShouldContain($"{configHostPath}:/root/.ssh/config:ro");
        ctx.Bus.Published.OfType<SucceedTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task script_node_fails_when_configured_ssh_key_is_missing()
    {
        var ctx = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        ctx.Bus.SeedWorkItemData(
            ctx.Command.WorkItemId,
            new JsonObject
            {
                ["node"] = new JsonObject
                {
                    ["style"] = "script",
                    ["spec"] = new JsonObject
                    {
                        ["image"] = "orchestraion/node",
                        ["body"] = "export const handler = () => ({ ok: true });",
                    },
                },
            }
        );

        var hostRoot = Path.Combine(Path.GetTempPath(), $"host-ws-{Guid.NewGuid():N}");
        var sshDir = Path.Combine(Path.GetTempPath(), $"ssh-{Guid.NewGuid():N}");
        Directory.CreateDirectory(sshDir);

        var dockerOptions = Options.Create(
            new DockerHostOptions
            {
                HostWorkspaceRoot = hostRoot,
                Ssh = new DockerSshOptions
                {
                    HostDirectory = sshDir,
                    Keys = ["missing-key"],
                    Config = "Host *\n",
                },
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            dockerOptions,
            new NullExecutionLogBroker(),
            CancellationToken.None
        );

        ctx.Runner.LastExecutable.ShouldBeNull();
        var fail = ctx.Bus.Published.OfType<FailTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
        fail.Reason.ShouldContain("missing-key");
    }

    [Fact]
    public async Task workspace_metadata_mounts_shared_directory_and_preserves_author_files()
    {
        var sharedName = Guid.NewGuid().ToString("D");
        var body = "export const handler = () => ({ ok: true });";
        var scriptData = new JsonObject
        {
            ["node"] = new JsonObject
            {
                ["style"] = "script",
                ["spec"] = new JsonObject
                {
                    ["image"] = "orchestraion/node",
                    ["body"] = body,
                },
            },
        };

        var ctx1 = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        ctx1.Bus.SeedWorkItemData(ctx1.Command.WorkItemId, scriptData.DeepClone().AsObject());
        ctx1.Bus.SeedWorkItemMetadata(
            ctx1.Command.WorkItemId,
            new JsonObject { ["workspace"] = sharedName }
        );
        ctx1.Runner.OnRun = () =>
        {
            var workspace = VolumeHost(ctx1.Runner.LastArguments!, "/workspace")!;
            var repoDir = Path.Combine(workspace, "repo");
            Directory.CreateDirectory(repoDir);
            File.WriteAllText(Path.Combine(repoDir, "README.md"), "cloned");
            File.WriteAllText(Path.Combine(workspace, "outputs.json"), "{\"stale\":true}");
        };

        var hostRoot = Path.Combine(Path.GetTempPath(), $"host-ws-{Guid.NewGuid():N}");
        var dockerOptions = Options.Create(new DockerHostOptions { HostWorkspaceRoot = hostRoot });

        await ExecuteHarnessHandler.Handle(
            ctx1.Command,
            ctx1.Bus,
            ctx1.Identity,
            ctx1.Accepts,
            ctx1.Runs,
            ctx1.Runner,
            ctx1.Skills,
            ctx1.Options,
            dockerOptions,
            new NullExecutionLogBroker(),
            CancellationToken.None
        );

        ctx1.Runner.LastArguments.ShouldNotBeNull();
        ctx1.Runner.LastArguments!.ShouldContain($"{hostRoot}/{sharedName}:/workspace");

        var ctx2 = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        ctx2.Bus.SeedWorkItemData(ctx2.Command.WorkItemId, scriptData.DeepClone().AsObject());
        ctx2.Bus.SeedWorkItemMetadata(
            ctx2.Command.WorkItemId,
            new JsonObject { ["workspace"] = sharedName }
        );
        var workspaceOutputsPreserved = false;
        var clonedFilePreserved = false;
        ctx2.Runner.OnRun = () =>
        {
            var workspace = VolumeHost(ctx2.Runner.LastArguments!, "/workspace")!;
            workspaceOutputsPreserved = File.Exists(Path.Combine(workspace, "outputs.json"));
            clonedFilePreserved = File.Exists(Path.Combine(workspace, "repo", "README.md"));
        };

        await ExecuteHarnessHandler.Handle(
            ctx2.Command,
            ctx2.Bus,
            ctx2.Identity,
            ctx2.Accepts,
            ctx2.Runs,
            ctx2.Runner,
            ctx2.Skills,
            ctx1.Options,
            dockerOptions,
            new NullExecutionLogBroker(),
            CancellationToken.None
        );

        VolumeHost(ctx2.Runner.LastArguments!, "/workspace")
            .ShouldBe(VolumeHost(ctx1.Runner.LastArguments!, "/workspace"));
        ctx2.Runner.LastArguments.ShouldNotBeNull();
        ctx2.Runner.LastArguments!.ShouldContain($"{hostRoot}/{sharedName}:/workspace");
        clonedFilePreserved.ShouldBeTrue();
        workspaceOutputsPreserved.ShouldBeTrue();
        ctx2.Bus.Published.OfType<SucceedTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task invalid_workspace_metadata_fails_before_starting_process()
    {
        var ctx = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        ctx.Bus.SeedWorkItemMetadata(
            ctx.Command.WorkItemId,
            new JsonObject { ["workspace"] = "../escape" }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        ctx.Runner.LastWorkingDirectory.ShouldBeNull();
        var fail = ctx.Bus.Published.OfType<FailTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
        fail.Reason.ShouldContain("invalid workspace metadata");
    }

    [Fact]
    public async Task script_with_no_output_ports_does_not_replace_work_item_data()
    {
        var ctx = Create(
            new HarnessProcessResult { Started = true, ExitCode = 0 },
            writeOutputs: new JsonObject
            {
                ["inputs"] = new JsonObject { ["passthrough"] = true },
            }
        );
        var issued = new JsonObject
        {
            ["node"] = new JsonObject
            {
                ["style"] = "script",
                ["spec"] = new JsonObject
                {
                    ["image"] = "orchestraion/node",
                    ["body"] = "export const handler = () => ({ inputs: { passthrough: true } });",
                },
            },
            ["inputs"] = new JsonObject { ["passthrough"] = true },
        };
        ctx.Bus.SeedWorkItemData(ctx.Command.WorkItemId, issued);

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        ctx.Bus.Requests.OfType<ReplaceWorkItemDataApi.Command>().ShouldBeEmpty();
        ctx.Bus.Published.OfType<SucceedTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task script_return_is_validated_and_written_to_work_item()
    {
        var portId = Guid.NewGuid();
        var ctx = Create(
            new HarnessProcessResult { Started = true, ExitCode = 0 },
            writeOutputs: new JsonObject
            {
                ["outputs"] = new JsonObject { ["outVar"] = 4 },
            }
        );
        ctx.Bus.SeedWorkItemData(
            ctx.Command.WorkItemId,
            new JsonObject
            {
                ["node"] = new JsonObject
                {
                    ["style"] = "script",
                    ["spec"] = new JsonObject
                    {
                        ["image"] = "orchestraion/node",
                        ["body"] =
                            "export const handler = () => ({ outputs: { outVar: 4 } });",
                    },
                    ["outputs"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["id"] = portId.ToString("D"),
                            ["name"] = "outVar",
                            ["schema"] = new JsonObject { ["type"] = "number" },
                        },
                    },
                },
                ["inputs"] = new JsonObject(),
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        var replace = ctx
            .Bus.Requests.OfType<ReplaceWorkItemDataApi.Command>()
            .ShouldHaveSingleItem();
        replace.Data.ShouldNotBeNull();
        replace.Data!["outputs"]![portId.ToString("D")]!.GetValue<int>().ShouldBe(4);
        replace.Expected.ShouldNotBeNull();
        replace.Expected!["data"].ShouldNotBeNull();
        ctx.Bus.Published.OfType<SucceedTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task missing_output_port_fails_naming_the_port()
    {
        var ctx = Create(
            new HarnessProcessResult { Started = true, ExitCode = 0 },
            writeOutputs: new JsonObject
            {
                ["outputs"] = new JsonObject { ["other"] = 1 },
            }
        );
        ctx.Bus.SeedWorkItemData(
            ctx.Command.WorkItemId,
            new JsonObject
            {
                ["node"] = new JsonObject
                {
                    ["style"] = "script",
                    ["spec"] = new JsonObject
                    {
                        ["image"] = "orchestraion/node",
                        ["body"] = "export const handler = () => ({ outputs: { other: 1 } });",
                    },
                    ["outputs"] = new JsonArray
                    {
                        new JsonObject
                        {
                            ["id"] = Guid.NewGuid().ToString("D"),
                            ["name"] = "needed",
                            ["schema"] = new JsonObject { ["type"] = "number" },
                        },
                    },
                },
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        var fail = ctx.Bus.Published.OfType<FailTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
        fail.Reason.ShouldContain("needed");
        ctx.Bus.Published.OfType<SucceedTrackedWorkItemApi.Command>().ShouldBeEmpty();
    }

    [Fact]
    public async Task skill_refs_are_materialized_into_workspace()
    {
        var capabilityId = Guid.NewGuid();
        var versionId = Guid.NewGuid();
        var ctx = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        ctx.Skills.Documents[(capabilityId, versionId)] = new SkillDocument(
            capabilityId,
            versionId,
            "# Hello\n"
        );
        ctx.Bus.SeedWorkItemData(
            ctx.Command.WorkItemId,
            new JsonObject
            {
                ["node"] = new JsonObject
                {
                    ["style"] = "harness",
                    ["spec"] = new JsonObject
                    {
                        ["skills"] = new JsonArray
                        {
                            new JsonObject
                            {
                                ["capabilityId"] = capabilityId.ToString("D"),
                                ["skillVersionId"] = versionId.ToString("D"),
                            },
                        },
                    },
                },
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        var inputHost = VolumeHost(ctx.Runner.LastArguments!, "/agent/input")!;
        var skillPath = Path.Combine(
            inputHost,
            "skills",
            capabilityId.ToString("D"),
            "SKILL.md"
        );
        (await File.ReadAllTextAsync(skillPath)).ShouldBe("# Hello\n");
        ctx.Bus.Published.OfType<SucceedTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task primary_skill_is_materialized_apart_from_supporting_skills()
    {
        var primaryCapability = Guid.NewGuid();
        var primaryVersion = Guid.NewGuid();
        var supportCapability = Guid.NewGuid();
        var supportVersion = Guid.NewGuid();
        var ctx = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        ctx.Skills.Documents[(primaryCapability, primaryVersion)] = new SkillDocument(
            primaryCapability,
            primaryVersion,
            "# Primary\n"
        );
        ctx.Skills.Documents[(supportCapability, supportVersion)] = new SkillDocument(
            supportCapability,
            supportVersion,
            "# Support\n"
        );
        ctx.Bus.SeedWorkItemData(
            ctx.Command.WorkItemId,
            new JsonObject
            {
                ["node"] = new JsonObject
                {
                    ["style"] = "harness",
                    ["spec"] = new JsonObject
                    {
                        ["primarySkill"] = new JsonObject
                        {
                            ["capabilityId"] = primaryCapability.ToString("D"),
                            ["skillVersionId"] = primaryVersion.ToString("D"),
                        },
                        ["skills"] = new JsonArray
                        {
                            new JsonObject
                            {
                                ["capabilityId"] = supportCapability.ToString("D"),
                                ["skillVersionId"] = supportVersion.ToString("D"),
                            },
                        },
                    },
                },
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        var inputHost = VolumeHost(ctx.Runner.LastArguments!, "/agent/input")!;
        (await File.ReadAllTextAsync(Path.Combine(inputHost, "primary", "SKILL.md")))
            .ShouldBe("# Primary\n");
        (
            await File.ReadAllTextAsync(
                Path.Combine(inputHost, "skills", supportCapability.ToString("D"), "SKILL.md")
            )
        ).ShouldBe("# Support\n");
        Directory
            .Exists(Path.Combine(inputHost, "skills", primaryCapability.ToString("D")))
            .ShouldBeFalse();
        ctx.Bus.Published.OfType<SucceedTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
    }

    [Fact]
    public async Task conflicting_skill_versions_fail_before_write()
    {
        var capabilityId = Guid.NewGuid();
        var firstVersion = Guid.NewGuid();
        var secondVersion = Guid.NewGuid();
        var ctx = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        ctx.Skills.Documents[(capabilityId, firstVersion)] = new SkillDocument(
            capabilityId,
            firstVersion,
            "# One\n"
        );
        ctx.Skills.Documents[(capabilityId, secondVersion)] = new SkillDocument(
            capabilityId,
            secondVersion,
            "# Two\n"
        );
        ctx.Bus.SeedWorkItemData(
            ctx.Command.WorkItemId,
            new JsonObject
            {
                ["node"] = new JsonObject
                {
                    ["style"] = "harness",
                    ["spec"] = new JsonObject
                    {
                        ["skills"] = new JsonArray
                        {
                            new JsonObject
                            {
                                ["capabilityId"] = capabilityId.ToString("D"),
                                ["skillVersionId"] = firstVersion.ToString("D"),
                            },
                            new JsonObject
                            {
                                ["capabilityId"] = capabilityId.ToString("D"),
                                ["skillVersionId"] = secondVersion.ToString("D"),
                            },
                        },
                    },
                },
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        var fail = ctx.Bus.Published.OfType<FailTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
        fail.Reason.ShouldContain("conflicting skill versions");
        ctx.Runner.Started.ShouldBeFalse();
        var skillDir = Path.Combine(
            ctx.Options.Value.WorkingDirectory,
            ctx.Command.RunId.ToString("D"),
            "skills",
            capabilityId.ToString("D")
        );
        Directory.Exists(skillDir).ShouldBeFalse();
    }

    [Fact]
    public async Task missing_skill_fails_before_start()
    {
        var capabilityId = Guid.NewGuid();
        var ctx = Create(new HarnessProcessResult { Started = true, ExitCode = 0 });
        ctx.Skills.ThrowOnGet = true;
        ctx.Bus.SeedWorkItemData(
            ctx.Command.WorkItemId,
            new JsonObject
            {
                ["node"] = new JsonObject
                {
                    ["style"] = "harness",
                    ["spec"] = new JsonObject
                    {
                        ["skills"] = new JsonArray
                        {
                            new JsonObject { ["capabilityId"] = capabilityId.ToString("D") },
                        },
                    },
                },
            }
        );

        await ExecuteHarnessHandler.Handle(
            ctx.Command,
            ctx.Bus,
            ctx.Identity,
            ctx.Accepts,
            ctx.Runs,
            ctx.Runner,
            ctx.Skills,
            ctx.Options,
            ctx.DockerOptions,
            ctx.Logs,
            CancellationToken.None
        );

        ctx.Runner.Started.ShouldBeFalse();
        var fail = ctx.Bus.Published.OfType<FailTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
        fail.Reason.ShouldContain("skill");
        fail.Reason.ShouldContain(capabilityId.ToString("D"));
    }

    [Fact]
    public async Task interrupted_while_still_claimed_resumes_as_first_attempt()
    {
        var identity = new WorkerNodeIdentity { Id = Guid.NewGuid() };
        var db = Path.Combine(Path.GetTempPath(), $"harness-accept-{Guid.NewGuid():N}.db");
        using var accepts = new HarnessAcceptStore(db);
        var command = new ExecuteHarness { WorkItemId = Guid.NewGuid(), RunId = Guid.NewGuid() };
        accepts.TryAccept(command.WorkItemId, command.RunId).ShouldBeTrue();
        accepts.TryBeginRunning(command.WorkItemId, command.RunId).ShouldBeTrue();

        var bus = new RecordingBus(
            identity.Id,
            new Dictionary<Guid, Guid> { [command.RunId] = command.WorkItemId }
        );
        bus.SeedStatus(command.WorkItemId, TrackedWorkItemStatuses.Claimed);
        var runner = new FixedRunner(new HarnessProcessResult { Started = true, ExitCode = 0 });
        var started = 0;
        runner.OnRun = () => Interlocked.Increment(ref started);

        await ExecuteHarnessHandler.Handle(
            command,
            bus,
            identity,
            accepts,
            new HarnessRunGate(),
            runner,
            new FakeSkillCache(),
            Options.Create(
                new HarnessHostOptions
                {
                    WorkingDirectory = Path.Combine(Path.GetTempPath(), $"ws-{Guid.NewGuid():N}"),
                }
            ),
            Options.Create(new DockerHostOptions()),
            new NullExecutionLogBroker(),
            CancellationToken.None
        );

        started.ShouldBe(1);
        bus.Requests.OfType<StartTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
        bus.Published.OfType<FailTrackedWorkItemApi.Command>().ShouldBeEmpty();
        bus.Published.OfType<SucceedTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
        accepts.GetState(command.WorkItemId, command.RunId).ShouldBe(HarnessAcceptState.Concluded);
    }

    [Fact]
    public async Task interrupted_after_start_fails_without_starting_process()
    {
        var identity = new WorkerNodeIdentity { Id = Guid.NewGuid() };
        var db = Path.Combine(Path.GetTempPath(), $"harness-accept-{Guid.NewGuid():N}.db");
        using var accepts = new HarnessAcceptStore(db);
        var command = new ExecuteHarness { WorkItemId = Guid.NewGuid(), RunId = Guid.NewGuid() };
        accepts.TryAccept(command.WorkItemId, command.RunId).ShouldBeTrue();
        accepts.TryBeginRunning(command.WorkItemId, command.RunId).ShouldBeTrue();

        var bus = new RecordingBus(
            identity.Id,
            new Dictionary<Guid, Guid> { [command.RunId] = command.WorkItemId }
        );
        bus.SeedStatus(command.WorkItemId, TrackedWorkItemStatuses.Running);
        var runner = new FixedRunner(new HarnessProcessResult { Started = true, ExitCode = 0 });
        var started = 0;
        runner.OnRun = () => Interlocked.Increment(ref started);

        await ExecuteHarnessHandler.Handle(
            command,
            bus,
            identity,
            accepts,
            new HarnessRunGate(),
            runner,
            new FakeSkillCache(),
            Options.Create(
                new HarnessHostOptions
                {
                    WorkingDirectory = Path.Combine(Path.GetTempPath(), $"ws-{Guid.NewGuid():N}"),
                }
            ),
            Options.Create(new DockerHostOptions()),
            new NullExecutionLogBroker(),
            CancellationToken.None
        );

        started.ShouldBe(0);
        bus.Requests.OfType<StartTrackedWorkItemApi.Command>().ShouldBeEmpty();
        var fail = bus.Published.OfType<FailTrackedWorkItemApi.Command>().ShouldHaveSingleItem();
        fail.Reason.ShouldContain("already running");
        fail.Expected!["status"]!.GetValue<string>().ShouldBe(TrackedWorkItemStatuses.Running);
        accepts.GetState(command.WorkItemId, command.RunId).ShouldBe(HarnessAcceptState.Concluded);
    }

    static void AssertSecretsMount(IReadOnlyList<string> args)
    {
        args.ShouldContain("ORCHESTRAION_SECRETS_SOCKET=/run/orchestraion/secrets.sock");
        var host = VolumeHost(args, "/run/orchestraion");
        host.ShouldNotBeNull();
        args.ShouldContain($"{host}:/run/orchestraion");
        args.ShouldNotContain(a => a.Contains("ghp_", StringComparison.OrdinalIgnoreCase));
        args.ShouldNotContain(a => a.Contains("github-token=", StringComparison.OrdinalIgnoreCase));
    }

    static string? VolumeHost(IReadOnlyList<string> args, string containerPath)
    {
        var suffix = $":{containerPath}";
        var suffixRo = $":{containerPath}:ro";
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (args[i] != "-v")
            {
                continue;
            }

            var volume = args[i + 1];
            if (volume.EndsWith(suffixRo, StringComparison.Ordinal))
            {
                return volume[..^suffixRo.Length];
            }

            if (volume.EndsWith(suffix, StringComparison.Ordinal))
            {
                return volume[..^suffix.Length];
            }
        }

        return null;
    }

    static bool HasWorkdir(IReadOnlyList<string> args, string workdir)
    {
        for (var i = 0; i < args.Count - 1; i++)
        {
            if (args[i] == "-w" && args[i + 1] == workdir)
            {
                return true;
            }
        }

        return false;
    }

    static TestContext Create(HarnessProcessResult result, JsonNode? writeOutputs = null)
    {
        var identity = new WorkerNodeIdentity { Id = Guid.NewGuid() };
        var db = Path.Combine(Path.GetTempPath(), $"harness-accept-{Guid.NewGuid():N}.db");
        var accepts = new HarnessAcceptStore(db);
        var command = new ExecuteHarness { WorkItemId = Guid.NewGuid(), RunId = Guid.NewGuid() };
        accepts.TryAccept(command.WorkItemId, command.RunId).ShouldBeTrue();
        return new TestContext(
            identity,
            accepts,
            new HarnessRunGate(),
            command,
            new RecordingBus(
                identity.Id,
                new Dictionary<Guid, Guid> { [command.RunId] = command.WorkItemId }
            ),
            new FixedRunner(result, writeOutputs),
            new FakeSkillCache(),
            Options.Create(
                new HarnessHostOptions
                {
                    Identity = "test-harness",
                    WorkingDirectory = Path.Combine(Path.GetTempPath(), $"ws-{Guid.NewGuid():N}"),
                }
            ),
            Options.Create(new DockerHostOptions()),
            new NullExecutionLogBroker()
        );
    }

    static async Task WaitUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        throw new TimeoutException();
    }

    sealed record TestContext(
        WorkerNodeIdentity Identity,
        HarnessAcceptStore Accepts,
        IHarnessRunGate Runs,
        ExecuteHarness Command,
        RecordingBus Bus,
        FixedRunner Runner,
        FakeSkillCache Skills,
        IOptions<HarnessHostOptions> Options,
        IOptions<DockerHostOptions> DockerOptions,
        IExecutionLogBroker Logs
    );

    sealed class FakeSkillCache : ISkillDocumentCache
    {
        public Dictionary<(Guid CapabilityId, Guid VersionId), SkillDocument> Documents { get; } =
            new();
        public bool ThrowOnGet { get; set; }

        public Task<SkillDocument> Get(
            SkillRef skillRef,
            IOrchestraionBus bus,
            CancellationToken cancellationToken
        )
        {
            if (ThrowOnGet)
            {
                throw new InvalidOperationException("skill not found");
            }

            var version = skillRef.SkillVersionId ?? Guid.Empty;
            if (Documents.TryGetValue((skillRef.CapabilityId, version), out var doc))
            {
                return Task.FromResult(doc);
            }

            throw new InvalidOperationException(
                $"skill '{skillRef.CapabilityId:D}' was not seeded in the fake cache"
            );
        }
    }

    sealed class FixedRunner(HarnessProcessResult result, JsonNode? writeOutputs = null)
        : IHarnessProcessRunner
    {
        public Action? OnRun { get; set; }

        public string? LastExecutable { get; private set; }
        public IReadOnlyList<string>? LastArguments { get; private set; }
        public string? LastWorkingDirectory { get; private set; }
        public bool Started { get; private set; }

        public async Task<HarnessProcessResult> Run(
            string workingDirectory,
            IReadOnlyDictionary<string, string> extraEnvironment,
            CancellationToken cancellationToken,
            string? executable = null,
            IReadOnlyList<string>? arguments = null
        )
        {
            LastWorkingDirectory = workingDirectory;
            LastExecutable = executable;
            LastArguments = arguments;
            Started = true;
            OnRun?.Invoke();
            if (writeOutputs is not null)
            {
                var outputRoot =
                    arguments is null
                        ? workingDirectory
                        : VolumeHost(arguments, "/agent/output") ?? workingDirectory;
                await File.WriteAllTextAsync(
                    Path.Combine(outputRoot, OutputPortValidation.OutputsFileName),
                    writeOutputs.ToJsonString()
                );
            }

            return result;
        }
    }

    sealed record CapturedRun(IReadOnlyList<string> Arguments, string WorkingDirectory);

    sealed class SequencingRunner(
        TaskCompletionSource gate,
        List<Guid> order,
        Dictionary<Guid, CapturedRun>? started = null
    ) : IHarnessProcessRunner
    {
        public async Task<HarnessProcessResult> Run(
            string workingDirectory,
            IReadOnlyDictionary<string, string> extraEnvironment,
            CancellationToken cancellationToken,
            string? executable = null,
            IReadOnlyList<string>? arguments = null
        )
        {
            var runId = Guid.Parse(extraEnvironment["ORCHESTRAION_RUN_ID"]);
            lock (order)
            {
                order.Add(runId);
            }

            if (started is not null)
            {
                arguments.ShouldNotBeNull();
                lock (started)
                {
                    started[runId] = new CapturedRun(arguments!, workingDirectory);
                }
            }

            await gate.Task.WaitAsync(cancellationToken);
            return new HarnessProcessResult { Started = true, ExitCode = 0 };
        }
    }

    sealed class RecordingBus(Guid holderId, Dictionary<Guid, Guid> workItemByRun) : IOrchestraionBus
    {
        public List<object> Requests { get; } = [];
        public List<object> Published { get; } = [];
        readonly object _gate = new();
        readonly Dictionary<Guid, string> _statusByItem = new();
        readonly Dictionary<Guid, JsonObject> _dataByItem = new();
        readonly Dictionary<Guid, JsonObject> _metadataByItem = new();

        public void SeedStatus(Guid workItemId, string status)
        {
            lock (_gate)
            {
                _statusByItem[workItemId] = status;
            }
        }

        public void SeedWorkItemData(Guid workItemId, JsonObject data)
        {
            lock (_gate)
            {
                _dataByItem[workItemId] = data;
            }
        }

        public void SeedWorkItemMetadata(Guid workItemId, JsonObject metadata)
        {
            lock (_gate)
            {
                _metadataByItem[workItemId] = metadata;
            }
        }

        public Task<TResponse> Request<TRequest, TResponse>(
            TRequest request,
            CancellationToken cancellationToken = default
        )
        {
            lock (_gate)
            {
                Requests.Add(request!);
                object response = request switch
                {
                    GetTrackedWorkItemApi.Query q => new GetTrackedWorkItemApi.Response
                    {
                        Id = q.Id,
                        Status = _statusByItem.GetValueOrDefault(
                            q.Id,
                            TrackedWorkItemStatuses.Claimed
                        ),
                        HolderId = holderId,
                    },
                    GetRunApi.Query q => new GetRunApi.Response
                    {
                        Id = q.Id,
                        WorkItemId = workItemByRun[q.Id],
                        Position = 1,
                        CreatedAt = DateTimeOffset.UtcNow,
                        Outcome = null,
                        OutcomeReason = null,
                        Data = new JsonObject(),
                        Metadata = new JsonObject(),
                    },
                    GetWorkItemApi.Query q => new GetWorkItemApi.Response
                    {
                        Id = q.Id,
                        Data = _dataByItem.TryGetValue(q.Id, out var data)
                            ? data.DeepClone()
                            : new JsonObject { ["goal"] = "do it" },
                        Status = "pending",
                        Metadata = _metadataByItem.TryGetValue(q.Id, out var metadata)
                            ? metadata.DeepClone().AsObject()
                            : new JsonObject(),
                        Relationships = [],
                    },
                    StartTrackedWorkItemApi.Command start => Start(start),
                    ReplaceWorkItemDataApi.Command replace => Replace(replace),
                    ReplaceRunDataApi.Command => Unit.Value,
                    GetCapabilityApi.Query => throw new NotSupportedException(
                        "use FakeSkillCache in unit tests"
                    ),
                    GetSkillVersionApi.Query => throw new NotSupportedException(
                        "use FakeSkillCache in unit tests"
                    ),
                    _ => throw new NotSupportedException(request!.GetType().Name),
                };

                return Task.FromResult((TResponse)response);
            }
        }

        public Task Publish<TEvent>(TEvent @event, CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                Published.Add(@event!);
            }

            return Task.CompletedTask;
        }

        Unit Start(StartTrackedWorkItemApi.Command start)
        {
            var current = _statusByItem.GetValueOrDefault(
                start.Id,
                TrackedWorkItemStatuses.Claimed
            );
            if (current != TrackedWorkItemStatuses.Claimed)
            {
                throw new InvalidOperationException(
                    $"Start refused: expected claimed, actual {current}"
                );
            }

            _statusByItem[start.Id] = TrackedWorkItemStatuses.Running;
            return Unit.Value;
        }

        Unit Replace(ReplaceWorkItemDataApi.Command replace)
        {
            if (
                replace.Expected is not null
                && replace.Expected.TryGetPropertyValue("data", out var expectedData)
                && expectedData is not null
            )
            {
                var current = _dataByItem.TryGetValue(replace.Id, out var data)
                    ? data
                    : new JsonObject();
                if (!JsonNode.DeepEquals(expectedData, current))
                {
                    throw new InvalidOperationException(
                        "Work item no longer matches the expected state."
                    );
                }
            }

            _dataByItem[replace.Id] =
                replace.Data as JsonObject ?? new JsonObject { ["value"] = replace.Data.DeepClone() };
            return Unit.Value;
        }
    }
}
