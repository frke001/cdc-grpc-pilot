using Grpc.Net.Client;
using InventoryService.Domain;
using Microsoft.Extensions.DependencyInjection;
using InventoryClient = CdcGrpcPilot.Inventory.Contracts.Inventory.InventoryClient;

namespace CdcGrpcPilot.ProviderTests.Infrastructure;

public sealed class InventoryClientFixture : IDisposable
{
    private readonly GrpcChannel _channel;

    public InventoryWebApplicationFactory Factory { get; } = new();

    public InventoryClient Client { get; }

    public InventoryClientFixture()
    {
        var handler = new ResponseVersionHandler(Factory.Server.CreateHandler());
        _channel = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions
        {
            HttpHandler = handler
        });
        Client = new InventoryClient(_channel);
        ResetCatalog();
    }

    public void ResetCatalog()
    {
        Factory.Services.GetRequiredService<InventoryCatalog>().ResetToSeed();
    }

    public void Dispose()
    {
        _channel.Dispose();
        Factory.Dispose();
    }
}

[CollectionDefinition(Name)]
public sealed class InventoryCollection : ICollectionFixture<InventoryClientFixture>
{
    public const string Name = "inventory-grpc";
}
