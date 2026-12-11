using Grpc.Core;
using CdcGrpcPilot.ProviderTests.Infrastructure;
using CdcGrpcPilot.Inventory.Contracts;
using InventoryClient = CdcGrpcPilot.Inventory.Contracts.Inventory.InventoryClient;

namespace CdcGrpcPilot.ProviderTests.Catalog;

[Collection(InventoryCollection.Name)]
public sealed class GetProductTests
{
    private readonly InventoryClient _client;

    public GetProductTests(InventoryClientFixture fixture)
    {
        fixture.ResetCatalog();
        _client = fixture.Client;
    }

    [Fact]
    public async Task GetProduct_KnownId_ReturnsCatalogFields()
    {
        var product = await GrpcAssert.Succeeds(
            () => _client.GetProductAsync(new GetProductRequest { ProductId = "laptop-001" }).ResponseAsync);

        Assert.Equal("laptop-001", product.ProductId);
        Assert.Equal("Laptop Pro 14", product.Name);
        Assert.Equal("SKU-LAP-14", product.Sku);
        Assert.Equal(8, product.AvailableQuantity);
    }

    [Fact]
    public async Task GetProduct_UnknownId_ReturnsOkWithEmptyProduct()
    {
        var product = await GrpcAssert.Succeeds(
            () => _client.GetProductAsync(new GetProductRequest { ProductId = "unknown-product" }).ResponseAsync);

        Assert.Equal("unknown-product", product.ProductId);
        Assert.Equal("", product.Name);
        Assert.Equal("", product.Sku);
        Assert.Equal(0, product.AvailableQuantity);
    }

    [Fact]
    public async Task GetProduct_EmptyId_ReturnsInvalidArgument()
    {
        await GrpcAssert.StatusCodeIs(
            StatusCode.InvalidArgument,
            () => _client.GetProductAsync(new GetProductRequest { ProductId = "" }).ResponseAsync);
    }
}
