using Grpc.Core;
using CdcGrpcPilot.ProviderTests.Infrastructure;
using CdcGrpcPilot.Inventory.Contracts;
using InventoryClient = CdcGrpcPilot.Inventory.Contracts.Inventory.InventoryClient;

namespace CdcGrpcPilot.ProviderTests.Stock;

[Collection(InventoryCollection.Name)]
public sealed class GetProductStockTests
{
    private readonly InventoryClient _client;

    public GetProductStockTests(InventoryClientFixture fixture)
    {
        fixture.ResetCatalog();
        _client = fixture.Client;
    }

    [Fact]
    public async Task GetProductStock_KnownId_ReturnsSeedQuantity()
    {
        var reply = await GrpcAssert.Succeeds(
            () => _client.GetProductStockAsync(new GetProductStockRequest { ProductId = "laptop-001" }).ResponseAsync);

        Assert.Equal("laptop-001", reply.ProductId);
        Assert.Equal("Laptop Pro 14", reply.ProductName);
        Assert.Equal(8, reply.AvailableQuantity);
    }

    [Fact]
    public async Task GetProductStock_UnknownId_ReturnsNotFound()
    {
        await GrpcAssert.StatusCodeIs(
            StatusCode.NotFound,
            () => _client.GetProductStockAsync(new GetProductStockRequest { ProductId = "unknown-product" }).ResponseAsync);
    }
}
