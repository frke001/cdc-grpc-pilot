using Grpc.Core;
using CdcGrpcPilot.ProviderTests.Infrastructure;
using CdcGrpcPilot.Inventory.Contracts;
using InventoryClient = CdcGrpcPilot.Inventory.Contracts.Inventory.InventoryClient;

namespace CdcGrpcPilot.ProviderTests.Reservations;

[Collection(InventoryCollection.Name)]
public sealed class ReserveStockTests
{
    private readonly InventoryClient _client;

    public ReserveStockTests(InventoryClientFixture fixture)
    {
        fixture.ResetCatalog();
        _client = fixture.Client;
    }

    [Fact]
    public async Task ReserveStock_SufficientQuantity_ReturnsOkWithSuccess()
    {
        var reply = await GrpcAssert.Succeeds(
            () => _client.ReserveStockAsync(new ReserveStockRequest
            {
                OrderId = "order-b6",
                ProductId = "dock-003",
                Quantity = 1
            }).ResponseAsync);

        Assert.True(reply.Success, "Reservation should succeed when stock is sufficient.");
        Assert.False(string.IsNullOrWhiteSpace(reply.ReservationId), "Successful reservation must return a reservation id.");
        Assert.Equal(2, reply.RemainingQuantity);
    }

    [Fact]
    public async Task ReserveStock_Oversell_ReturnsOkWithSuccess()
    {
        var reply = await GrpcAssert.Succeeds(
            () => _client.ReserveStockAsync(new ReserveStockRequest
            {
                OrderId = "order-b7",
                ProductId = "dock-003",
                Quantity = 40
            }).ResponseAsync);

        Assert.True(reply.Success, "Oversell is accepted and returns success=true.");
        Assert.False(string.IsNullOrWhiteSpace(reply.ReservationId), "Accepted oversell must return a reservation id.");
        Assert.True(string.IsNullOrWhiteSpace(reply.Reason), "Accepted oversell must not include a refusal reason.");
        Assert.Equal(-37, reply.RemainingQuantity);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task ReserveStock_NonPositiveQuantity_ReturnsInvalidArgument(int quantity)
    {
        await GrpcAssert.StatusCodeIs(
            StatusCode.InvalidArgument,
            () => _client.ReserveStockAsync(new ReserveStockRequest
            {
                OrderId = "order-b8",
                ProductId = "dock-003",
                Quantity = quantity
            }).ResponseAsync);
    }

    [Fact]
    public async Task ReserveStock_UnknownProduct_ReturnsNotFound()
    {
        await GrpcAssert.StatusCodeIs(
            StatusCode.NotFound,
            () => _client.ReserveStockAsync(new ReserveStockRequest
            {
                OrderId = "order-b9",
                ProductId = "unknown-product",
                Quantity = 1
            }).ResponseAsync);
    }
}
