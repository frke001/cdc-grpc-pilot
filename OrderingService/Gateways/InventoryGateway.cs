using CdcGrpcPilot.Inventory.Contracts;

namespace OrderingService.Gateways;

public sealed class InventoryGateway(Inventory.InventoryClient client)
{
    public async Task<ProductView> GetProductAsync(string productId, CancellationToken cancellationToken)
    {
        var product = await client.GetProductAsync(
            new GetProductRequest { ProductId = productId },
            cancellationToken: cancellationToken);

        var stock = await client.GetProductStockAsync(
            new GetProductStockRequest { ProductId = productId },
            cancellationToken: cancellationToken);

        return new ProductView(
            product.ProductId,
            product.Name,
            product.Sku,
            stock.AvailableQuantity);
    }

    public async Task<IReadOnlyList<CatalogItemView>> ListCatalogAsync(CancellationToken cancellationToken)
    {
        var items = new List<CatalogItemView>();
        using var call = client.ListProducts(new ListProductsRequest(), cancellationToken: cancellationToken);

        while (await call.ResponseStream.MoveNext(cancellationToken))
        {
            var product = call.ResponseStream.Current;
            items.Add(new CatalogItemView(product.ProductId, product.Name, product.Sku, product.AvailableQuantity));
        }

        return items;
    }

    public async Task<IReadOnlyList<StockTickView>> WatchStockAsync(
        string productId,
        int updateCount,
        CancellationToken cancellationToken)
    {
        var ticks = new List<StockTickView>();
        using var call = client.WatchStock(
            new WatchStockRequest { ProductId = productId, UpdateCount = updateCount },
            cancellationToken: cancellationToken);

        while (await call.ResponseStream.MoveNext(cancellationToken))
        {
            var update = call.ResponseStream.Current;
            ticks.Add(new StockTickView(update.ProductId, update.AvailableQuantity, update.Sequence));
        }

        return ticks;
    }

    public async Task<OrderResultView> PlaceOrderAsync(
        string orderId,
        string productId,
        int quantity,
        CancellationToken cancellationToken)
    {
        var reply = await client.ReserveStockAsync(
            new ReserveStockRequest
            {
                OrderId = orderId,
                ProductId = productId,
                Quantity = quantity
            },
            cancellationToken: cancellationToken);

        return new OrderResultView(reply.Success, reply.ReservationId, reply.Reason, reply.RemainingQuantity);
    }

    public async Task<ReleaseResultView> CancelReservationAsync(string reservationId, CancellationToken cancellationToken)
    {
        var reply = await client.ReleaseStockAsync(
            new ReleaseStockRequest { ReservationId = reservationId },
            cancellationToken: cancellationToken);

        return new ReleaseResultView(reply.Released, reply.ProductId, reply.RemainingQuantity);
    }

    public async Task<AdjustResultView> AdjustStockAsync(
        IEnumerable<StockDelta> deltas,
        CancellationToken cancellationToken)
    {
        using var call = client.AdjustStock(cancellationToken: cancellationToken);

        foreach (var delta in deltas)
        {
            await call.RequestStream.WriteAsync(new StockAdjustment
            {
                ProductId = delta.ProductId,
                Delta = delta.Delta
            });
        }

        await call.RequestStream.CompleteAsync();
        var reply = await call.ResponseAsync;
        return new AdjustResultView(reply.AppliedCount, reply.RejectedCount, reply.LastError);
    }

    public async Task<IReadOnlyList<ReservationAckView>> SyncReservationsAsync(
        IEnumerable<ReservationCommand> commands,
        CancellationToken cancellationToken)
    {
        using var call = client.SyncReservations(cancellationToken: cancellationToken);
        var acks = new List<ReservationAckView>();

        var responseTask = Task.Run(async () =>
        {
            while (await call.ResponseStream.MoveNext(cancellationToken))
            {
                var ack = call.ResponseStream.Current;
                acks.Add(new ReservationAckView(ack.EventId, ack.Accepted, ack.Message, ack.ReservationId));
            }
        }, cancellationToken);

        foreach (var command in commands)
        {
            await call.RequestStream.WriteAsync(new ReservationEvent
            {
                EventId = command.EventId,
                Kind = command.Kind,
                OrderId = command.OrderId ?? string.Empty,
                ProductId = command.ProductId ?? string.Empty,
                Quantity = command.Quantity,
                ReservationId = command.ReservationId ?? string.Empty
            });
        }

        await call.RequestStream.CompleteAsync();
        await responseTask;
        return acks;
    }
}

public sealed record ProductView(string ProductId, string Name, string Sku, int AvailableQuantity);

public sealed record CatalogItemView(string ProductId, string Name, string Sku, int AvailableQuantity);

public sealed record StockTickView(string ProductId, int AvailableQuantity, int Sequence);

public sealed record OrderResultView(bool Success, string ReservationId, string Reason, int RemainingQuantity);

public sealed record ReleaseResultView(bool Released, string ProductId, int RemainingQuantity);

public sealed record StockDelta(string ProductId, int Delta);

public sealed record AdjustResultView(int AppliedCount, int RejectedCount, string LastError);

public sealed record ReservationCommand(
    string EventId,
    ReservationEventKind Kind,
    string? OrderId,
    string? ProductId,
    int Quantity,
    string? ReservationId);

public sealed record ReservationAckView(string EventId, bool Accepted, string Message, string ReservationId);
