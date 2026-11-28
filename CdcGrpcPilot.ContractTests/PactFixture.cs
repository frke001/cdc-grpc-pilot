using Grpc.Net.Client;
using CdcGrpcPilot.Cdc;
using InventoryClient = CdcGrpcPilot.Inventory.Contracts.Inventory.InventoryClient;

namespace CdcGrpcPilot.ContractTests;

public sealed class PactFixture : IAsyncLifetime
{
    public GrpcPact Pact { get; } = new();

    public InventoryClient CreateClient() =>
        new(GrpcChannel.ForAddress(Pact.MockUri));

    public async Task InitializeAsync() => await Pact.StartAsync();

    public async Task DisposeAsync() => await Pact.DisposeAsync();
}

[CollectionDefinition(Name)]
public sealed class PactCollection : ICollectionFixture<PactFixture>
{
    public const string Name = "cdc-pact-consumer";
}
