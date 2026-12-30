extern alias DelegateWorkflow;

using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Shouldly;
using NodeDelegateGateScriptRunner = DelegateWorkflow::Orchestraion.DelegateWorkflow.Execution.NodeDelegateGateScriptRunner;

namespace Orchestraion.Tests.DelegateWorkflows;

public class AwaitPrApprovalGateTests
{
    [Fact]
    public async Task an_open_unreviewed_pull_request_arms_a_github_wake()
    {
        var listener = new HttpListener();
        var prefix = $"http://127.0.0.1:{FreePort()}/";
        listener.Prefixes.Add(prefix);
        listener.Start();
        var serve = Serve(listener);

        try
        {
            var body = await File.ReadAllTextAsync(GateBodyPath());
            body = body.Replace(
                "import { withSecret } from '/opt/orchestraion/secrets.mjs';",
                "const withSecret = async (_name, _opts, handler) => handler('token');",
                StringComparison.Ordinal
            );
            body = body.Replace(
                "const GITHUB_API = 'https://api.github.com';",
                $"const GITHUB_API = '{prefix.TrimEnd('/')}';",
                StringComparison.Ordinal
            );

            var runner = new NodeDelegateGateScriptRunner();
            var result = await runner.Run(
                body,
                new JsonObject
                {
                    ["in"] = new JsonObject
                    {
                        ["pullRequest"] = new JsonObject
                        {
                            ["pullRequestUrl"] = "https://github.com/acme/widgets/pull/7",
                        },
                    },
                }
            );

            result.Error.ShouldBeNull();
            result.Ready.ShouldBeFalse();
            result.Arm.ShouldNotBeNull();
            result.Arm.Source.ShouldBe("github");
            result.Arm.Match["owner"]!.GetValue<string>().ShouldBe("acme");
            result.Arm.Match["repo"]!.GetValue<string>().ShouldBe("widgets");
            result.Arm.Match["pullNumber"]!.GetValue<int>().ShouldBe(7);
        }
        finally
        {
            listener.Stop();
            await serve;
        }
    }

    static async Task Serve(HttpListener listener)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (Exception) when (!listener.IsListening)
            {
                return;
            }

            var path = context.Request.Url?.AbsolutePath ?? "";
            var json = path.EndsWith("/reviews", StringComparison.Ordinal)
                ? "[]"
                : """{"merged":false,"state":"open","head":{"sha":"abc"}}""";
            var bytes = Encoding.UTF8.GetBytes(json);
            context.Response.StatusCode = 200;
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }

    static int FreePort()
    {
        var listener = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    static string GateBodyPath()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var path = Path.Combine(
                dir.FullName,
                ".delegate-workflows",
                "clone-implement-pr",
                "nodes",
                "e91785f1-0034-4ecc-9d5a-31e91cd30885",
                "body.mjs"
            );
            if (File.Exists(path))
            {
                return path;
            }
        }

        throw new InvalidOperationException("Await PR approval body.mjs was not found.");
    }
}
