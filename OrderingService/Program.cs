using System.Text.Json.Serialization;
using Grpc.Core;
using CdcGrpcPilot.Inventory.Contracts;
using Microsoft.AspNetCore.Mvc;
using OrderingService.Gateways;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
});

var scalarEnabled = builder.Configuration.GetValue("Scalar:Enabled", false);
if (scalarEnabled)
{
    builder.Services.AddOpenApi();
}

builder.Services.AddScoped<InventoryGateway>();
builder.Services.AddGrpcClient<Inventory.InventoryClient>(options =>
{
    options.Address = new Uri(builder.Configuration["Inventory:Address"] ?? "http://localhost:5100");
});

var app = builder.Build();

if (scalarEnabled)
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.MapGet("/products/{productId}", async (string productId, InventoryGateway inventory, CancellationToken cancellationToken) =>
{
    try
    {
        return Results.Ok(await inventory.GetProductAsync(productId, cancellationToken));
    }
    catch (RpcException ex)
    {
        return MapRpc(ex);
    }
});

app.MapGet("/products/{productId}/watch", async (
    string productId,
    InventoryGateway inventory,
    CancellationToken cancellationToken,
    [FromQuery] int updateCount = 3) =>
{
    try
    {
        return Results.Ok(await inventory.WatchStockAsync(productId, updateCount, cancellationToken));
    }
    catch (RpcException ex)
    {
        return MapRpc(ex);
    }
});

app.MapGet("/catalog", async (InventoryGateway inventory, CancellationToken cancellationToken) =>
{
    try
    {
        return Results.Ok(await inventory.ListCatalogAsync(cancellationToken));
    }
    catch (RpcException ex)
    {
        return MapRpc(ex);
    }
});

app.MapPost("/orders", async (PlaceOrderRequest request, InventoryGateway inventory, CancellationToken cancellationToken) =>
{
    try
    {
        var result = await inventory.PlaceOrderAsync(
            request.OrderId,
            request.ProductId,
            request.Quantity,
            cancellationToken);

        return result.Success ? Results.Ok(result) : Results.UnprocessableEntity(result);
    }
    catch (RpcException ex)
    {
        return MapRpc(ex);
    }
});

app.MapPost("/orders/cancel", async (CancelReservationRequest request, InventoryGateway inventory, CancellationToken cancellationToken) =>
{
    try
    {
        return Results.Ok(await inventory.CancelReservationAsync(request.ReservationId, cancellationToken));
    }
    catch (RpcException ex)
    {
        return MapRpc(ex);
    }
});

app.MapPost("/stock/adjust", async (AdjustStockRequest request, InventoryGateway inventory, CancellationToken cancellationToken) =>
{
    try
    {
        var deltas = request.Adjustments.Select(item => new StockDelta(item.ProductId, item.Delta));
        return Results.Ok(await inventory.AdjustStockAsync(deltas, cancellationToken));
    }
    catch (RpcException ex)
    {
        return MapRpc(ex);
    }
});

app.MapPost("/reservations/sync", async (SyncReservationsRequest request, InventoryGateway inventory, CancellationToken cancellationToken) =>
{
    try
    {
        var commands = request.Events.Select(item => new ReservationCommand(
            item.EventId,
            item.Kind,
            item.OrderId,
            item.ProductId,
            item.Quantity,
            item.ReservationId));

        return Results.Ok(await inventory.SyncReservationsAsync(commands, cancellationToken));
    }
    catch (RpcException ex)
    {
        return MapRpc(ex);
    }
});

app.Run();

static IResult MapRpc(RpcException exception) => exception.StatusCode switch
{
    StatusCode.InvalidArgument => Results.BadRequest(new { error = exception.Status.Detail }),
    StatusCode.NotFound => Results.NotFound(new { error = exception.Status.Detail }),
    StatusCode.FailedPrecondition => Results.Conflict(new { error = exception.Status.Detail }),
    _ => Results.Problem(exception.Status.Detail, statusCode: 502)
};

internal sealed record PlaceOrderRequest(string OrderId, string ProductId, int Quantity);

internal sealed record CancelReservationRequest(string ReservationId);

internal sealed record AdjustStockRequest(IReadOnlyList<AdjustStockItem> Adjustments);

internal sealed record AdjustStockItem(string ProductId, int Delta);

internal sealed record SyncReservationsRequest(IReadOnlyList<SyncReservationItem> Events);

internal sealed record SyncReservationItem(
    string EventId,
    ReservationEventKind Kind,
    string? OrderId,
    string? ProductId,
    int Quantity,
    string? ReservationId);
