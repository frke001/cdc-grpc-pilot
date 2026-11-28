using Microsoft.AspNetCore.Mvc.Testing;

namespace CdcGrpcPilot.ProviderTests.Infrastructure;

/// <summary>
/// In-process host of the real InventoryService (gRPC + catalog). Not a mock.
/// TestServer replaces Kestrel, so the localhost:5100 endpoint from appsettings.json is never bound.
/// </summary>
public sealed class InventoryWebApplicationFactory : WebApplicationFactory<Program>;
