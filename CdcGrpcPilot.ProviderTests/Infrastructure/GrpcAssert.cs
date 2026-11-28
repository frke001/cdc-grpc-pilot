using Grpc.Core;

namespace CdcGrpcPilot.ProviderTests.Infrastructure;

internal static class GrpcAssert
{
    public static async Task StatusCodeIs(StatusCode expected, Func<Task> action)
    {
        try
        {
            await action();
            Assert.Fail($"Expected gRPC {expected}, but the call succeeded.");
        }
        catch (RpcException ex)
        {
            Assert.True(
                ex.StatusCode == expected,
                $"Expected gRPC {expected}, but got {ex.StatusCode}: {ex.Status.Detail}");
        }
    }

    public static async Task<T> Succeeds<T>(Func<Task<T>> action)
    {
        try
        {
            return await action();
        }
        catch (RpcException ex)
        {
            Assert.Fail($"Expected a successful gRPC response, but got {ex.StatusCode}: {ex.Status.Detail}");
            return default!;
        }
    }

    public static async Task Succeeds(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (RpcException ex)
        {
            Assert.Fail($"Expected a successful gRPC response, but got {ex.StatusCode}: {ex.Status.Detail}");
        }
    }
}
