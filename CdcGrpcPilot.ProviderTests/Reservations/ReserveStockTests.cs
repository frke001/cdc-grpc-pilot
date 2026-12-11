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
    public async Task ReserveStock_Oversell_ReturnsOkWithSuccessFalse()
    {
        var reply = await GrpcAssert.Succeeds(
            () => _client.ReserveStockAsync(new ReserveStockRequest
            {
                OrderId = "order-b7",
                ProductId = "dock-003",
                Quantity = 40
            }).ResponseAsync);

        Assert.False(reply.Success, "Oversell must be refused with success=false, not a gRPC error.");
        Assert.True(string.IsNullOrWhiteSpace(reply.ReservationId), "Refused reservation must not allocate a reservation id.");
        Assert.False(string.IsNullOrWhiteSpace(reply.Reason), "Refused reservation must include a reason.");
        Assert.Equal(3, reply.RemainingQuantity);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(-1, 4)]
    public async Task ReserveStock_NonPositiveQuantity_ReturnsOkWithSuccess(int quantity, int remaining)
    {
        var reply = await GrpcAssert.Succeeds(
            () => _client.ReserveStockAsync(new ReserveStockRequest
            {
                OrderId = "order-b8",
                ProductId = "dock-003",
                Quantity = quantity
            }).ResponseAsync);

        Assert.True(reply.Success, "A non-positive quantity is accepted and returns success=true.");
        Assert.False(string.IsNullOrWhiteSpace(reply.ReservationId), "Accepted reservation must return a reservation id.");
        Assert.True(string.IsNullOrWhiteSpace(reply.Reason), "Accepted reservation must not include a refusal reason.");
        Assert.Equal(remaining, reply.RemainingQuantity);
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
