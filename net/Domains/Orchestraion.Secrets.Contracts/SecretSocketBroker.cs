using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Orchestraion.MessageBus;

namespace Orchestraion.Secrets.Contracts;

/// <summary>
/// Per-run Unix socket that reveals named secrets to a orchestraion/node container or a host-side Node
/// one-shot (via <c>ORCHESTRAION_SECRETS_SOCKET</c>). The process never receives the secret as an
/// environment variable.
/// </summary>
public sealed class SecretSocketBroker : IAsyncDisposable
{
    public const string ContainerSocketPath = "/run/orchestraion/secrets.sock";
    public const string ContainerMountPath = "/run/orchestraion";
    public const string SocketEnvironmentVariable = "ORCHESTRAION_SECRETS_SOCKET";

    public string HostDirectory { get; }
    public string SocketPath => Path.Combine(HostDirectory, SocketFileName);

    public async Task Dispose()
    {
        await _cts.CancelAsync().ConfigureAwait(false);
        try
        {
            _listener.Dispose();
        }
        catch (ObjectDisposedException)
        {
            // already closed
        }

        try
        {
            await _acceptLoop.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // shutting down
        }
        catch (ObjectDisposedException)
        {
            // listener closed
        }

        _cts.Dispose();

        try
        {
            if (Directory.Exists(HostDirectory))
            {
                Directory.Delete(HostDirectory, recursive: true);
            }
        }
        catch (IOException)
        {
            // best-effort cleanup
        }
    }

    async ValueTask IAsyncDisposable.DisposeAsync() => await Dispose().ConfigureAwait(false);

    public static Task<SecretSocketBroker> Start(
        Guid runId,
        IOrchestraionBus bus,
        CancellationToken cancellationToken
    )
    {
        cancellationToken.ThrowIfCancellationRequested();
        var hostDirectory = Directory.CreateTempSubdirectory($"orchestraion-secrets-{runId:N}-").FullName;
        var socketPath = Path.Combine(hostDirectory, SocketFileName);
        if (File.Exists(socketPath))
        {
            File.Delete(socketPath);
        }

        var listener = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        listener.Bind(new UnixDomainSocketEndPoint(socketPath));
        listener.Listen(8);

        var broker = new SecretSocketBroker(hostDirectory, listener, bus);
        broker._acceptLoop = broker.AcceptLoop();
        return Task.FromResult(broker);
    }

    async Task AcceptLoop()
    {
        while (!_cts.IsCancellationRequested)
        {
            Socket client;
            try
            {
                client = await _listener.AcceptAsync(_cts.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }
            catch (SocketException)
            {
                if (_cts.IsCancellationRequested)
                {
                    return;
                }

                continue;
            }

            _ = HandleClient(client);
        }
    }

    async Task HandleClient(Socket client)
    {
        using (client)
        await using (var stream = new NetworkStream(client, ownsSocket: false))
        using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true))
        await using (var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), bufferSize: 1024, leaveOpen: true) { AutoFlush = true })
        {
            try
            {
                var line = await reader.ReadLineAsync(_cts.Token).ConfigureAwait(false);
                var reply = await Reveal(line).ConfigureAwait(false);
                await writer.WriteLineAsync(reply).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                try
                {
                    await writer
                        .WriteLineAsync(JsonSerializer.Serialize(new { error = RevealFailure(ex) }))
                        .ConfigureAwait(false);
                }
                catch
                {
                    // client gone
                }
            }
        }
    }

    async Task<string> Reveal(string? line)
    {
        if (string.IsNullOrWhiteSpace(line))
        {
            return JsonSerializer.Serialize(new { error = "secret request is required" });
        }

        RevealRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<RevealRequest>(
                line,
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true }
            );
        }
        catch (JsonException)
        {
            return JsonSerializer.Serialize(new { error = "secret request was not valid JSON" });
        }

        if (request is null || string.IsNullOrWhiteSpace(request.Name))
        {
            return JsonSerializer.Serialize(new { error = "secret name is required" });
        }

        if (string.IsNullOrWhiteSpace(request.PublicKey))
        {
            return JsonSerializer.Serialize(new { error = "publicKey is required" });
        }

        Guid? projectId = null;
        if (!string.IsNullOrWhiteSpace(request.ProjectId))
        {
            if (!Guid.TryParse(request.ProjectId, out var parsed))
            {
                return JsonSerializer.Serialize(new { error = "projectId must be a UUID" });
            }

            projectId = parsed;
        }

        try
        {
            var revealed = await _bus
                .Request<RevealSecretApi.Query, RevealSecretApi.Response>(
                    new RevealSecretApi.Query
                    {
                        Name = request.Name,
                        ProjectId = projectId,
                        PublicKey = request.PublicKey.Trim(),
                    },
                    _cts.Token
                )
                .ConfigureAwait(false);
            return JsonSerializer.Serialize(new { envelope = revealed.Envelope }, BusJson.Options);
        }
        catch (BusException ex)
        {
            return JsonSerializer.Serialize(new { error = ex.Error.Message });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return JsonSerializer.Serialize(new { error = RevealFailure(ex) });
        }
    }

    static string RevealFailure(Exception ex)
    {
        var message = string.IsNullOrWhiteSpace(ex.Message) ? ex.GetType().Name : ex.Message.Trim();
        if (message.Length > 300)
        {
            message = message[..300];
        }

        return $"secret reveal failed: {ex.GetType().Name}: {message}";
    }

    const string SocketFileName = "secrets.sock";

    readonly Socket _listener;
    readonly IOrchestraionBus _bus;
    readonly CancellationTokenSource _cts = new();
    Task _acceptLoop = Task.CompletedTask;

    SecretSocketBroker(string hostDirectory, Socket listener, IOrchestraionBus bus)
    {
        HostDirectory = hostDirectory;
        _listener = listener;
        _bus = bus;
    }

    sealed class RevealRequest
    {
        public string? Name { get; set; }
        public string? ProjectId { get; set; }
        public string? PublicKey { get; set; }
    }
}
