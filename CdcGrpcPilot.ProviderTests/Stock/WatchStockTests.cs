using Grpc.Core;
using CdcGrpcPilot.ProviderTests.Infrastructure;
using CdcGrpcPilot.Inventory.Contracts;
using InventoryClient = CdcGrpcPilot.Inventory.Contracts.Inventory.InventoryClient;

namespace CdcGrpcPilot.ProviderTests.Stock;

[Collection(InventoryCollection.Name)]
public sealed class WatchStockTests
{
    private readonly InventoryClient _client;

    public WatchStockTests(InventoryClientFixture fixture)
    {
        fixture.ResetCatalog();
        _client = fixture.Client;
    }

    [Fact]
    public async Task WatchStock_KnownId_StreamsRequestedUpdates()
    {
        var updates = await GrpcAssert.Succeeds(async () =>
        {
            using var call = _client.WatchStock(new WatchStockRequest
            {
                ProductId = "laptop-001",
                UpdateCount = 2
            });

            var items = new List<StockUpdate>();
            while (await call.ResponseStream.MoveNext(CancellationToken.None))
            {
                items.Add(call.ResponseStream.Current);
            }

            return items;
        });

        Assert.Equal(2, updates.Count);
        Assert.All(updates, u => Assert.Equal("laptop-001", u.ProductId));
        Assert.Equal(1, updates[0].Sequence);
        Assert.Equal(2, updates[1].Sequence);
    }

    [Fact]
    public async Task WatchStock_UnknownId_ReturnsNotFound()
    {
        using var call = _client.WatchStock(new WatchStockRequest
        {
            ProductId = "unknown-product",
            UpdateCount = 1
        });

        await GrpcAssert.StatusCodeIs(
            StatusCode.NotFound,
            async () =>
            {
                while (await call.ResponseStream.MoveNext(CancellationToken.None))
                {
                }
            });
    }
}
