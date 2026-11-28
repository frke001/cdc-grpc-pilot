using Grpc.Core;
using CdcGrpcPilot.ProviderTests.Infrastructure;
using CdcGrpcPilot.Inventory.Contracts;
using InventoryClient = CdcGrpcPilot.Inventory.Contracts.Inventory.InventoryClient;

namespace CdcGrpcPilot.ProviderTests.Reservations;

[Collection(InventoryCollection.Name)]
public sealed class ReleaseStockTests
{
    private readonly InventoryClient _client;

    public ReleaseStockTests(InventoryClientFixture fixture)
    {
        fixture.ResetCatalog();
        _client = fixture.Client;
    }

    [Fact]
    public async Task ReleaseStock_UnknownReservation_ReturnsNotFound()
    {
        await GrpcAssert.StatusCodeIs(
            StatusCode.NotFound,
            () => _client.ReleaseStockAsync(new ReleaseStockRequest
            {
                ReservationId = "does-not-exist"
            }).ResponseAsync);
    }

    [Fact]
    public async Task ReleaseStock_AfterReserve_RestoresQuantity()
    {
        var reserved = await GrpcAssert.Succeeds(
            () => _client.ReserveStockAsync(new ReserveStockRequest
            {
                OrderId = "order-b11",
                ProductId = "dock-003",
                Quantity = 1
            }).ResponseAsync);

        var released = await GrpcAssert.Succeeds(
            () => _client.ReleaseStockAsync(new ReleaseStockRequest
            {
                ReservationId = reserved.ReservationId
            }).ResponseAsync);

        Assert.True(released.Released, "Release of an existing reservation should succeed.");
        Assert.Equal("dock-003", released.ProductId);
        Assert.Equal(3, released.RemainingQuantity);

        var stock = await GrpcAssert.Succeeds(
            () => _client.GetProductStockAsync(new GetProductStockRequest { ProductId = "dock-003" }).ResponseAsync);
        Assert.Equal(3, stock.AvailableQuantity);
    }
}
