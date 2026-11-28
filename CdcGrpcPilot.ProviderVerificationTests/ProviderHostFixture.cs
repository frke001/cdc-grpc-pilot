using System.Diagnostics;
using System.Net.Sockets;
using Grpc.Net.Client;
using CdcGrpcPilot.Cdc;

namespace CdcGrpcPilot.ProviderVerificationTests;

public sealed class ProviderHostFixture : IAsyncLifetime
{
    private readonly CdcOptions _options = new();
    private Process? _process;

    public CdcOptions Options => _options;

    public ConsumerSchema Schema { get; } = ConsumerSchema.FromGeneratedConsumerProto();

    public GrpcChannel Channel { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var uri = new Uri(_options.ProviderAddress);
        if (!await IsListeningAsync(uri.Port))
        {
            StartProvider(uri);
            await WaitForPortAsync(uri.Port, TimeSpan.FromSeconds(45));
        }

        Channel = GrpcChannel.ForAddress(_options.ProviderAddress);
    }

    public async Task DisposeAsync()
    {
        Channel.Dispose();
        if (_process is null)
        {
            return;
        }

        try
        {
            if (!_process.HasExited)
            {
                _process.Kill(entireProcessTree: true);
                await _process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
        }
        catch (InvalidOperationException)
        {
        }
        finally
        {
            _process.Dispose();
            _process = null;
        }
    }

    private void StartProvider(Uri uri)
    {
        var dll = Path.Combine(
            RepoPaths.FindDirectoryWithSolution(),
            "InventoryService",
            "bin",
            "Debug",
            "net10.0",
            "InventoryService.dll");
        var exe = Path.ChangeExtension(dll, ".exe");
        if (!File.Exists(dll) && !File.Exists(exe))
        {
            throw new FileNotFoundException(
                $"Provider binary not found at '{dll}'. Build InventoryService, or start it on {_options.ProviderAddress}.",
                dll);
        }

        var start = new ProcessStartInfo
        {
            FileName = File.Exists(exe) ? exe : "dotnet",
            WorkingDirectory = Path.GetDirectoryName(dll)!,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (!File.Exists(exe))
        {
            start.ArgumentList.Add(dll);
        }

        start.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
        start.Environment["ASPNETCORE_URLS"] = uri.ToString();

        _process = Process.Start(start)
            ?? throw new InvalidOperationException($"Failed to start InventoryService from '{dll}'.");
        _process.BeginOutputReadLine();
        _process.BeginErrorReadLine();
    }

    private static async Task WaitForPortAsync(int port, TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            if (await IsListeningAsync(port))
            {
                return;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException($"InventoryService did not listen on port {port} within {timeout}.");
    }

    private static async Task<bool> IsListeningAsync(int port)
    {
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync("127.0.0.1", port);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}

[CollectionDefinition(Name)]
public sealed class ProviderVerifyCollection : ICollectionFixture<ProviderHostFixture>
{
    public const string Name = "cdc-pact-provider";
}
