using Grpc.Core;
using Grpc.Net.Client;
using Google.Protobuf;
using System.Text.Json;

namespace CdcGrpcPilot.Cdc;

public static class GenericGrpcInvoker
{
    private static readonly Marshaller<byte[]> Bytes = Marshallers.Create(
        payload => payload,
        payload => payload);

    public static async Task<(StatusCode Status, JsonElement? Payload)> InvokeAsync(
        GrpcChannel channel,
        ConsumerSchema schema,
        PactInteraction interaction)
    {
        var method = schema.RequireUnary(interaction.Rpc);
        var request = schema.ParseRequest(method, interaction.Request);
        var grpcMethod = new Method<byte[], byte[]>(
            MethodType.Unary,
            method.Service.FullName,
            method.Name,
            Bytes,
            Bytes);

        try
        {
            var bytes = await channel.CreateCallInvoker()
                .AsyncUnaryCall(grpcMethod, host: null, new CallOptions(), request.ToByteArray());
            var message = schema.ParseResponseBytes(method, bytes);
            return (StatusCode.OK, schema.Format(message));
        }
        catch (RpcException ex)
        {
            return (ex.StatusCode, null);
        }
    }

    public static void AssertMatches(PactInteraction interaction, StatusCode actualStatus, JsonElement? actualPayload)
    {
        var expectedStatus = ConsumerSchema.ParseStatus(interaction.Expected.Status);
        if (actualStatus != expectedStatus)
        {
            throw new InvalidOperationException(
                $"Interaction '{interaction.Description}': expected status {interaction.Expected.Status} but gRPC returned {ConsumerSchema.StatusName(actualStatus)}.");
        }

        if (expectedStatus == StatusCode.OK)
        {
            if (actualPayload is null)
            {
                throw new InvalidOperationException(
                    $"Interaction '{interaction.Description}': expected OK payload but the call returned no message.");
            }

            if (interaction.Expected.Response is { } expected)
            {
                JsonPayloadAssert.ContainsExpected(expected, actualPayload.Value);
            }

            return;
        }

        if (actualPayload is not null)
        {
            throw new InvalidOperationException(
                $"Interaction '{interaction.Description}': expected status {interaction.Expected.Status} but the call returned a payload.");
        }
    }
}
