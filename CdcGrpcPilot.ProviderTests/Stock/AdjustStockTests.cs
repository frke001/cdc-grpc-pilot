using Grpc.Core;
using CdcGrpcPilot.ProviderTests.Infrastructure;
using CdcGrpcPilot.Inventory.Contracts;
using InventoryClient = CdcGrpcPilot.Inventory.Contracts.Inventory.InventoryClient;

namespace CdcGrpcPilot.ProviderTests.Stock;

[Collection(InventoryCollection.Name)]
public sealed class AdjustStockTests
{
    private readonly InventoryClient _client;

    public AdjustStockTests(InventoryClientFixture fixture)
    {
        fixture.ResetCatalog();
        _client = fixture.Client;
    }

    [Fact]
    public async Task AdjustStock_NegativeOneOnMouse_LeavesQuantity24()
    {
        var reply = await GrpcAssert.Succeeds(async () =>
        {
            using var call = _client.AdjustStock();
            await call.RequestStream.WriteAsync(new StockAdjustment
            {
                ProductId = "mouse-002",
                Delta = -1
            });
            await call.RequestStream.CompleteAsync();
            return await call.ResponseAsync;
        });

        Assert.Equal(1, reply.AppliedCount);
        Assert.Equal(0, reply.RejectedCount);

        var stock = await GrpcAssert.Succeeds(
            () => _client.GetProductStockAsync(new GetProductStockRequest { ProductId = "mouse-002" }).ResponseAsync);
        Assert.Equal(24, stock.AvailableQuantity);
    }

    [Fact]
    public async Task AdjustStock_WouldGoNegative_ReturnsFailedPrecondition()
    {
        using var call = _client.AdjustStock();
        await call.RequestStream.WriteAsync(new StockAdjustment
        {
            ProductId = "mouse-002",
            Delta = -26
        });
        await call.RequestStream.CompleteAsync();

        await GrpcAssert.StatusCodeIs(
            StatusCode.FailedPrecondition,
            () => call.ResponseAsync);
    }
}
