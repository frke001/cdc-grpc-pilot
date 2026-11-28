using CdcGrpcPilot.ProviderTests.Infrastructure;
using CdcGrpcPilot.Inventory.Contracts;
using InventoryClient = CdcGrpcPilot.Inventory.Contracts.Inventory.InventoryClient;

namespace CdcGrpcPilot.ProviderTests.Catalog;

[Collection(InventoryCollection.Name)]
public sealed class ListProductsTests
{
    private readonly InventoryClient _client;

    public ListProductsTests(InventoryClientFixture fixture)
    {
        fixture.ResetCatalog();
        _client = fixture.Client;
    }

    [Fact]
    public async Task ListProducts_ReturnsFourSeedProductsIncludingLaptop()
    {
        var products = await GrpcAssert.Succeeds(async () =>
        {
            using var call = _client.ListProducts(new ListProductsRequest());
            var items = new List<Product>();
            while (await call.ResponseStream.MoveNext(CancellationToken.None))
            {
                items.Add(call.ResponseStream.Current);
            }

            return items;
        });

        Assert.Equal(4, products.Count);
        Assert.Contains(products, p => p.ProductId == "laptop-001");
    }
}
