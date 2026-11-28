using InventoryService.Domain;
using InventoryService.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddSingleton<InventoryCatalog>();
builder.Services.AddGrpc();

var app = builder.Build();

app.MapGrpcService<InventoryGrpcService>();
app.MapGet("/", () => "InventoryService gRPC endpoint. Use a gRPC client on http://localhost:5100.");

app.Run();

public partial class Program;
