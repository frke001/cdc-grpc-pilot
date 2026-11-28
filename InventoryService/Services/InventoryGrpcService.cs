using Grpc.Core;
using CdcGrpcPilot.Inventory.Contracts;
using InventoryService.Domain;

namespace InventoryService.Services;

public sealed class InventoryGrpcService(InventoryCatalog catalog) : Inventory.InventoryBase
{
    public override Task<Product> GetProduct(GetProductRequest request, ServerCallContext context)
    {
        EnsureProductId(request.ProductId);

        var item = catalog.GetProduct(request.ProductId);
        if (item is null)
        {
            return Task.FromResult(new Product { ProductId = request.ProductId });
        }

        return Task.FromResult(ToProduct(item));
    }

    public override Task<GetProductStockReply> GetProductStock(GetProductStockRequest request, ServerCallContext context)
    {
        EnsureProductId(request.ProductId);

        var item = catalog.GetProduct(request.ProductId)
            ?? throw ProductNotFound(request.ProductId);

        return Task.FromResult(new GetProductStockReply
        {
            ProductId = item.ProductId,
            ProductName = item.Name,
            AvailableQuantity = item.AvailableQuantity
        });
    }

    public override Task<ReserveStockReply> ReserveStock(ReserveStockRequest request, ServerCallContext context)
    {
        EnsureProductId(request.ProductId);

        if (string.IsNullOrWhiteSpace(request.OrderId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "order_id is required."));
        }

        if (request.Quantity <= 0)
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "quantity must be greater than zero."));
        }

        var result = catalog.Reserve(request.OrderId, request.ProductId, request.Quantity);
        if (!result.ProductExists)
        {
            throw ProductNotFound(request.ProductId);
        }

        return Task.FromResult(new ReserveStockReply
        {
            Success = result.Success,
            ReservationId = result.ReservationId,
            Reason = result.Reason,
            RemainingQuantity = result.RemainingQuantity
        });
    }

    public override Task<ReleaseStockReply> ReleaseStock(ReleaseStockRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.ReservationId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "reservation_id is required."));
        }

        var result = catalog.Release(request.ReservationId);
        if (!result.Found)
        {
            throw new RpcException(new Status(StatusCode.NotFound, $"Reservation '{request.ReservationId}' was not found."));
        }

        return Task.FromResult(new ReleaseStockReply
        {
            Released = true,
            ProductId = result.ProductId,
            RemainingQuantity = result.RemainingQuantity
        });
    }

    public override async Task ListProducts(
        ListProductsRequest request,
        IServerStreamWriter<Product> responseStream,
        ServerCallContext context)
    {
        foreach (var item in catalog.ListProducts())
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            await responseStream.WriteAsync(ToProduct(item));
        }
    }

    public override async Task WatchStock(
        WatchStockRequest request,
        IServerStreamWriter<StockUpdate> responseStream,
        ServerCallContext context)
    {
        EnsureProductId(request.ProductId);

        var updateCount = request.UpdateCount <= 0 ? 3 : request.UpdateCount;
        for (var sequence = 1; sequence <= updateCount; sequence++)
        {
            context.CancellationToken.ThrowIfCancellationRequested();

            var item = catalog.GetProduct(request.ProductId)
                ?? throw ProductNotFound(request.ProductId);

            await responseStream.WriteAsync(new StockUpdate
            {
                ProductId = item.ProductId,
                AvailableQuantity = item.AvailableQuantity,
                Sequence = sequence
            });

            if (sequence < updateCount)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), context.CancellationToken);
            }
        }
    }

    public override async Task<AdjustStockReply> AdjustStock(
        IAsyncStreamReader<StockAdjustment> requestStream,
        ServerCallContext context)
    {
        var applied = 0;
        var rejected = 0;
        var lastError = string.Empty;

        await foreach (var adjustment in requestStream.ReadAllAsync(context.CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(adjustment.ProductId) || adjustment.Delta == 0)
            {
                rejected++;
                lastError = "Each adjustment needs a product_id and a non-zero delta.";
                continue;
            }

            var result = catalog.ApplyAdjustment(adjustment.ProductId, adjustment.Delta);
            if (result.Applied)
            {
                applied++;
                continue;
            }

            rejected++;
            lastError = result.Error;

            if (result.ProductExists)
            {
                throw new RpcException(new Status(StatusCode.FailedPrecondition, result.Error));
            }
        }

        return new AdjustStockReply
        {
            AppliedCount = applied,
            RejectedCount = rejected,
            LastError = lastError
        };
    }

    public override async Task SyncReservations(
        IAsyncStreamReader<ReservationEvent> requestStream,
        IServerStreamWriter<ReservationAck> responseStream,
        ServerCallContext context)
    {
        await foreach (var evt in requestStream.ReadAllAsync(context.CancellationToken))
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            await responseStream.WriteAsync(HandleReservationEvent(evt));
        }
    }

    private ReservationAck HandleReservationEvent(ReservationEvent evt)
    {
        if (string.IsNullOrWhiteSpace(evt.EventId))
        {
            return new ReservationAck
            {
                EventId = evt.EventId,
                Accepted = false,
                Message = "event_id is required."
            };
        }

        switch (evt.Kind)
        {
            case ReservationEventKind.Reserve:
                if (evt.Quantity <= 0 || string.IsNullOrWhiteSpace(evt.ProductId) || string.IsNullOrWhiteSpace(evt.OrderId))
                {
                    return Reject(evt.EventId, "reserve events need order_id, product_id and a positive quantity.");
                }

                var reserved = catalog.Reserve(evt.OrderId, evt.ProductId, evt.Quantity);
                if (!reserved.ProductExists)
                {
                    return Reject(evt.EventId, $"Product '{evt.ProductId}' was not found.");
                }

                if (!reserved.Success)
                {
                    return Reject(evt.EventId, reserved.Reason);
                }

                return new ReservationAck
                {
                    EventId = evt.EventId,
                    Accepted = true,
                    Message = "Reservation accepted.",
                    ReservationId = reserved.ReservationId
                };

            case ReservationEventKind.Release:
                if (string.IsNullOrWhiteSpace(evt.ReservationId))
                {
                    return Reject(evt.EventId, "release events need reservation_id.");
                }

                var released = catalog.Release(evt.ReservationId);
                if (!released.Found)
                {
                    return Reject(evt.EventId, $"Reservation '{evt.ReservationId}' was not found.");
                }

                return new ReservationAck
                {
                    EventId = evt.EventId,
                    Accepted = true,
                    Message = "Reservation released.",
                    ReservationId = evt.ReservationId
                };

            default:
                return Reject(evt.EventId, "Unsupported reservation event kind.");
        }
    }

    private static ReservationAck Reject(string eventId, string message) => new()
    {
        EventId = eventId,
        Accepted = false,
        Message = message
    };

    private static Product ToProduct(InventoryItem item) => new()
    {
        ProductId = item.ProductId,
        Name = item.Name,
        Sku = item.Sku,
        AvailableQuantity = item.AvailableQuantity
    };

    private static void EnsureProductId(string productId)
    {
        if (string.IsNullOrWhiteSpace(productId))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "product_id is required."));
        }
    }

    private static RpcException ProductNotFound(string productId) =>
        new(new Status(StatusCode.NotFound, $"Product '{productId}' was not found."));
}
