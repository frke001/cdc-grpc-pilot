using Grpc.Core;
using CdcGrpcPilot.Cdc;
using CdcGrpcPilot.Inventory.Contracts;

namespace CdcGrpcPilot.ContractTests;

[Collection(PactCollection.Name)]
public sealed class ConsumerPactTests
{
    private readonly PactFixture _fixture;

    public ConsumerPactTests(PactFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public async Task GetProduct_unknown_returns_not_found()
    {
        _fixture.Pact.UponReceiving("get unknown product")
            .WithRpc("GetProduct")
            .WithRequest(new { product_id = "unknown-product" })
            .WillRespond()
            .WithStatus(StatusCode.NotFound);

        var client = _fixture.CreateClient();
        await GrpcAssert.StatusCodeIs(
            StatusCode.NotFound,
            () => client.GetProductAsync(new GetProductRequest { ProductId = "unknown-product" }).ResponseAsync);
    }

    [Fact]
    public async Task GetProduct_empty_id_returns_invalid_argument()
    {
        _fixture.Pact.UponReceiving("get product with empty id")
            .WithRpc("GetProduct")
            .WithRequest(new { product_id = "" })
            .WillRespond()
            .WithStatus(StatusCode.InvalidArgument);

        var client = _fixture.CreateClient();
        await GrpcAssert.StatusCodeIs(
            StatusCode.InvalidArgument,
            () => client.GetProductAsync(new GetProductRequest { ProductId = "" }).ResponseAsync);
    }

    [Fact]
    public async Task GetProduct_known_laptop_returns_catalog_fields()
    {
        _fixture.Pact.UponReceiving("get known laptop")
            .WithRpc("GetProduct")
            .WithRequest(new { product_id = "laptop-001" })
            .WillRespond()
            .WithStatus(StatusCode.OK)
            .WithJsonBody(new
            {
                product_id = "laptop-001",
                name = "Laptop Pro 14",
                sku = "SKU-LAP-14",
                available_quantity = 8
            });

        var client = _fixture.CreateClient();
        var product = await GrpcAssert.Succeeds(
            () => client.GetProductAsync(new GetProductRequest { ProductId = "laptop-001" }).ResponseAsync);
        Assert.Equal("laptop-001", product.ProductId);
        Assert.Equal("Laptop Pro 14", product.Name);
        Assert.Equal("SKU-LAP-14", product.Sku);
        Assert.Equal(8, product.AvailableQuantity);
    }

    [Fact]
    public async Task GetProductStock_known_laptop()
    {
        _fixture.Pact.UponReceiving("get stock for known laptop")
            .WithRpc("GetProductStock")
            .WithRequest(new { product_id = "laptop-001" })
            .WillRespond()
            .WithStatus(StatusCode.OK)
            .WithJsonBody(new
            {
                product_id = "laptop-001",
                product_name = "Laptop Pro 14",
                available_quantity = 8
            });

        var client = _fixture.CreateClient();
        var stock = await GrpcAssert.Succeeds(
            () => client.GetProductStockAsync(new GetProductStockRequest { ProductId = "laptop-001" }).ResponseAsync);
        Assert.Equal("laptop-001", stock.ProductId);
        Assert.Equal(8, stock.AvailableQuantity);
    }

    [Fact]
    public async Task GetProductStock_unknown_returns_not_found()
    {
        _fixture.Pact.UponReceiving("get stock for unknown product")
            .WithRpc("GetProductStock")
            .WithRequest(new { product_id = "unknown-product" })
            .WillRespond()
            .WithStatus(StatusCode.NotFound);

        var client = _fixture.CreateClient();
        await GrpcAssert.StatusCodeIs(
            StatusCode.NotFound,
            () => client.GetProductStockAsync(new GetProductStockRequest { ProductId = "unknown-product" }).ResponseAsync);
    }

    [Fact]
    public async Task ReserveStock_success_on_mouse()
    {
        _fixture.Pact.UponReceiving("reserve one mouse")
            .WithRpc("ReserveStock")
            .WithRequest(new { order_id = "order-cdc-ok", product_id = "mouse-002", quantity = 1 })
            .WillRespond()
            .WithStatus(StatusCode.OK)
            .WithJsonBody(new
            {
                success = true,
                remaining_quantity = 24
            });

        var client = _fixture.CreateClient();
        var reply = await GrpcAssert.Succeeds(
            () => client.ReserveStockAsync(new ReserveStockRequest
            {
                OrderId = "order-cdc-ok",
                ProductId = "mouse-002",
                Quantity = 1
            }).ResponseAsync);
        Assert.True(reply.Success, "Reservation should succeed when stock is sufficient.");
        Assert.Equal(24, reply.RemainingQuantity);
    }

    [Fact]
    public async Task ReserveStock_oversell_returns_success_false()
    {
        _fixture.Pact.UponReceiving("reserve more dock than available")
            .WithRpc("ReserveStock")
            .WithRequest(new { order_id = "order-cdc-oversell", product_id = "dock-003", quantity = 40 })
            .WillRespond()
            .WithStatus(StatusCode.OK)
            .WithJsonBody(new
            {
                success = false,
                remaining_quantity = 3
            });

        var client = _fixture.CreateClient();
        var reply = await GrpcAssert.Succeeds(
            () => client.ReserveStockAsync(new ReserveStockRequest
            {
                OrderId = "order-cdc-oversell",
                ProductId = "dock-003",
                Quantity = 40
            }).ResponseAsync);
        Assert.False(reply.Success, "Oversell must be refused with success=false, not a gRPC error.");
        Assert.Equal(3, reply.RemainingQuantity);
    }

    [Fact]
    public async Task ReserveStock_non_positive_quantity()
    {
        _fixture.Pact.UponReceiving("reserve zero quantity")
            .WithRpc("ReserveStock")
            .WithRequest(new { order_id = "order-cdc-invalid", product_id = "dock-003", quantity = 0 })
            .WillRespond()
            .WithStatus(StatusCode.InvalidArgument);

        var client = _fixture.CreateClient();
        await GrpcAssert.StatusCodeIs(
            StatusCode.InvalidArgument,
            () => client.ReserveStockAsync(new ReserveStockRequest
            {
                OrderId = "order-cdc-invalid",
                ProductId = "dock-003",
                Quantity = 0
            }).ResponseAsync);
    }

    [Fact]
    public async Task ReserveStock_unknown_product()
    {
        _fixture.Pact.UponReceiving("reserve unknown product")
            .WithRpc("ReserveStock")
            .WithRequest(new { order_id = "order-cdc-missing", product_id = "unknown-product", quantity = 1 })
            .WillRespond()
            .WithStatus(StatusCode.NotFound);

        var client = _fixture.CreateClient();
        await GrpcAssert.StatusCodeIs(
            StatusCode.NotFound,
            () => client.ReserveStockAsync(new ReserveStockRequest
            {
                OrderId = "order-cdc-missing",
                ProductId = "unknown-product",
                Quantity = 1
            }).ResponseAsync);
    }

    [Fact]
    public async Task ReleaseStock_unknown_reservation()
    {
        _fixture.Pact.UponReceiving("release unknown reservation")
            .WithRpc("ReleaseStock")
            .WithRequest(new { reservation_id = "does-not-exist" })
            .WillRespond()
            .WithStatus(StatusCode.NotFound);

        var client = _fixture.CreateClient();
        await GrpcAssert.StatusCodeIs(
            StatusCode.NotFound,
            () => client.ReleaseStockAsync(new ReleaseStockRequest { ReservationId = "does-not-exist" }).ResponseAsync);
    }

    [Fact]
    public async Task ReleaseStock_empty_id()
    {
        _fixture.Pact.UponReceiving("release with empty reservation id")
            .WithRpc("ReleaseStock")
            .WithRequest(new { reservation_id = "" })
            .WillRespond()
            .WithStatus(StatusCode.InvalidArgument);

        var client = _fixture.CreateClient();
        await GrpcAssert.StatusCodeIs(
            StatusCode.InvalidArgument,
            () => client.ReleaseStockAsync(new ReleaseStockRequest { ReservationId = "" }).ResponseAsync);
    }
}
