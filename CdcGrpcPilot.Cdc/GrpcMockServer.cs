using System.Buffers.Binary;
using System.Net;
using Google.Protobuf;
using Google.Protobuf.Reflection;
using Grpc.Core;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace CdcGrpcPilot.Cdc;

/// <summary>
/// HTTP/2 gRPC unary mock: no generated server base. Matches full method path + request payload.
/// </summary>
public sealed class GrpcMockServer : IAsyncDisposable
{
    private readonly ConsumerSchema _schema;
    private readonly List<PactInteraction> _interactions = [];
    private readonly object _gate = new();
    private WebApplication? _app;

    public GrpcMockServer(ConsumerSchema schema)
    {
        _schema = schema;
    }

    public Uri Uri { get; private set; } = null!;

    public IReadOnlyList<PactInteraction> Snapshot()
    {
        lock (_gate)
        {
            return _interactions.ToArray();
        }
    }

    public void Add(PactInteraction interaction)
    {
        lock (_gate)
        {
            _interactions.Add(interaction);
        }
    }

    public async Task StartAsync()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = HttpProtocols.Http2);
        });

        _app = builder.Build();
        _app.Run(HandleAsync);
        await _app.StartAsync();

        var address = _app.Services.GetRequiredService<IServer>()
            .Features.Get<IServerAddressesFeature>()
            ?.Addresses.FirstOrDefault()
            ?? throw new InvalidOperationException("gRPC mock host has no address.");

        Uri = new Uri(address);
    }

    public async ValueTask DisposeAsync()
    {
        if (_app is null)
        {
            return;
        }

        await _app.StopAsync();
        await _app.DisposeAsync();
        _app = null;
    }

    private async Task HandleAsync(HttpContext context)
    {
        if (!HttpMethods.IsPost(context.Request.Method))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        // e.g. /inventory.Inventory/GetProduct
        var path = context.Request.Path.Value ?? "";
        byte[] payload;
        try
        {
            payload = await GrpcFrame.ReadUnaryPayloadAsync(context.Request.Body);
        }
        catch (InvalidOperationException ex)
        {
            await WriteStatusAsync(context, StatusCode.Internal, ex.Message);
            return;
        }

        PactInteraction? match;
        MethodDescriptorException? schemaError = null;
        lock (_gate)
        {
            match = FindMatch(path, payload, out schemaError);
        }

        if (schemaError is not null)
        {
            await WriteStatusAsync(context, StatusCode.Internal, schemaError.Message);
            return;
        }

        if (match is null)
        {
            await WriteStatusAsync(
                context,
                StatusCode.FailedPrecondition,
                $"No matching contract interaction for {path}.");
            return;
        }

        match.Consumed = true;
        var expectedStatus = ConsumerSchema.ParseStatus(match.Expected.Status);
        if (expectedStatus != StatusCode.OK)
        {
            await WriteStatusAsync(context, expectedStatus, $"Mocked {match.Rpc} failure.");
            return;
        }

        if (match.Expected.Response is not { } body)
        {
            await WriteStatusAsync(context, StatusCode.Internal, $"Interaction '{match.Description}' is missing a response body.");
            return;
        }

        try
        {
            var method = _schema.RequireUnary(match.Rpc);
            var reply = _schema.ParseResponse(method, body);
            await WriteMessageAsync(context, reply);
        }
        catch (Exception ex)
        {
            await WriteStatusAsync(context, StatusCode.Internal, ex.Message);
        }
    }

    // Resolves the first unconsumed interaction that matches the request path and payload, or null if none match.
    private PactInteraction? FindMatch(string path, byte[] payload, out MethodDescriptorException? error)
    {
        error = null;
        foreach (var interaction in _interactions)
        {
            if (interaction.Consumed)
            {
                continue;
            }

            MethodDescriptor method;
            try
            {
                method = _schema.RequireUnary(interaction.Rpc);
            }
            catch (InvalidOperationException ex)
            {
                error = new MethodDescriptorException(ex.Message);
                return null;
            }

            if (!string.Equals(ConsumerSchema.FullPath(method), path, StringComparison.Ordinal))
            {
                continue;
            }

            IMessage actual;
            IMessage expected;
            try
            {
                actual = _schema.ParseRequestBytes(method, payload);
                expected = _schema.ParseRequest(method, interaction.Request);
            }
            catch (Exception ex)
            {
                error = new MethodDescriptorException(ex.Message);
                return null;
            }

            if (actual.Equals(expected))
            {
                return interaction;
            }
        }

        return null;
    }

    private static async Task WriteMessageAsync(HttpContext context, IMessage message)
    {
        context.Response.ContentType = "application/grpc";
        context.Response.Headers.Append("grpc-encoding", "identity");
        await context.Response.Body.WriteAsync(GrpcFrame.Encode(message.ToByteArray()));
        context.Response.AppendTrailer("grpc-status", "0");
        context.Response.AppendTrailer("grpc-message", "");
    }

    private static async Task WriteStatusAsync(HttpContext context, StatusCode status, string message)
    {
        context.Response.ContentType = "application/grpc";
        context.Response.Headers.Append("grpc-encoding", "identity");
        await context.Response.Body.WriteAsync(GrpcFrame.Encode([]));
        context.Response.AppendTrailer("grpc-status", ((int)status).ToString());
        context.Response.AppendTrailer("grpc-message", Uri.EscapeDataString(message));
    }

    private sealed class MethodDescriptorException(string message) : Exception(message);
}

internal static class GrpcFrame
{
    public static async Task<byte[]> ReadUnaryPayloadAsync(Stream body)
    {
        var header = new byte[5];
        await ReadExactAsync(body, header);
        if (header[0] != 0)
        {
            throw new InvalidOperationException("Compressed gRPC frames are not supported by the contract mock.");
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(1));
        var payload = new byte[length];
        if (length > 0)
        {
            await ReadExactAsync(body, payload);
        }

        return payload;
    }

    public static byte[] Encode(byte[] payload)
    {
        var frame = new byte[5 + payload.Length];
        frame[0] = 0;
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(1), (uint)payload.Length);
        payload.CopyTo(frame, 5);
        return frame;
    }

    private static async Task ReadExactAsync(Stream stream, byte[] buffer)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset));
            if (read == 0)
            {
                throw new InvalidOperationException("Unexpected end of gRPC frame.");
            }

            offset += read;
        }
    }
}
