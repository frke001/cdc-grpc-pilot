namespace InventoryService.Domain;

public sealed class InventoryCatalog
{
    private readonly object _gate = new();
    private readonly Dictionary<string, InventoryItem> _items;
    private readonly Dictionary<string, Reservation> _reservations = new(StringComparer.OrdinalIgnoreCase);

    public InventoryCatalog()
    {
        _items = CreateSeed();
    }

    public void ResetToSeed()
    {
        lock (_gate)
        {
            _items.Clear();
            foreach (var pair in CreateSeed())
            {
                _items[pair.Key] = pair.Value;
            }

            _reservations.Clear();
        }
    }

    private static Dictionary<string, InventoryItem> CreateSeed() =>
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["laptop-001"] = new("laptop-001", "Laptop Pro 14", "SKU-LAP-14", 8),
            ["mouse-002"] = new("mouse-002", "Wireless Mouse", "SKU-MOU-02", 25),
            ["dock-003"] = new("dock-003", "USB-C Dock", "SKU-DOK-03", 3),
            ["keyboard-004"] = new("keyboard-004", "Mechanical Keyboard", "SKU-KEY-04", 12)
        };

    public IReadOnlyList<InventoryItem> ListProducts()
    {
        lock (_gate)
        {
            return _items.Values
                .Select(item => item.Snapshot())
                .ToArray();
        }
    }

    public InventoryItem? GetProduct(string productId)
    {
        lock (_gate)
        {
            return _items.TryGetValue(productId, out var item) ? item.Snapshot() : null;
        }
    }

    public ReservationResult Reserve(string orderId, string productId, int quantity)
    {
        lock (_gate)
        {
            if (!_items.TryGetValue(productId, out var item))
            {
                return ReservationResult.NotFound(productId);
            }

            if (item.AvailableQuantity < quantity)
            {
                return ReservationResult.Rejected(
                    productId,
                    item.AvailableQuantity,
                    "Insufficient stock for the requested product.");
            }

            item.AvailableQuantity -= quantity;
            var reservationId = Guid.NewGuid().ToString("n");
            _reservations[reservationId] = new Reservation(reservationId, orderId, productId, quantity);
            return ReservationResult.Accepted(reservationId, productId, item.AvailableQuantity);
        }
    }

    public ReleaseResult Release(string reservationId)
    {
        lock (_gate)
        {
            if (!_reservations.Remove(reservationId, out var reservation))
            {
                return ReleaseResult.NotFound();
            }

            var item = _items[reservation.ProductId];
            item.AvailableQuantity += reservation.Quantity;
            return ReleaseResult.Released(reservation.ProductId, item.AvailableQuantity);
        }
    }

    public AdjustmentResult ApplyAdjustment(string productId, int delta)
    {
        lock (_gate)
        {
            if (!_items.TryGetValue(productId, out var item))
            {
                return AdjustmentResult.MissingProduct(productId);
            }

            var nextQuantity = item.AvailableQuantity + delta;
            if (nextQuantity < 0)
            {
                return AdjustmentResult.WouldGoNegative(productId, item.AvailableQuantity);
            }

            item.AvailableQuantity = nextQuantity;
            return AdjustmentResult.Succeeded(productId, item.AvailableQuantity);
        }
    }
}

public sealed class InventoryItem(string productId, string name, string sku, int availableQuantity)
{
    public string ProductId { get; } = productId;
    public string Name { get; } = name;
    public string Sku { get; } = sku;
    public int AvailableQuantity { get; set; } = availableQuantity;

    public InventoryItem Snapshot() => new(ProductId, Name, Sku, AvailableQuantity);
}

public sealed record Reservation(string ReservationId, string OrderId, string ProductId, int Quantity);

public sealed record ReservationResult(
    bool ProductExists,
    bool Success,
    string ReservationId,
    string ProductId,
    int RemainingQuantity,
    string Reason)
{
    public static ReservationResult NotFound(string productId) =>
        new(false, false, string.Empty, productId, 0, "Product was not found.");

    public static ReservationResult Rejected(string productId, int remaining, string reason) =>
        new(true, false, string.Empty, productId, remaining, reason);

    public static ReservationResult Accepted(string reservationId, string productId, int remaining) =>
        new(true, true, reservationId, productId, remaining, string.Empty);
}

public sealed record ReleaseResult(bool Found, string ProductId, int RemainingQuantity)
{
    public static ReleaseResult NotFound() => new(false, string.Empty, 0);

    public static ReleaseResult Released(string productId, int remaining) =>
        new(true, productId, remaining);
}

public sealed record AdjustmentResult(
    bool Applied,
    bool ProductExists,
    string ProductId,
    int RemainingQuantity,
    string Error)
{
    public static AdjustmentResult MissingProduct(string productId) =>
        new(false, false, productId, 0, $"Product '{productId}' was not found.");

    public static AdjustmentResult WouldGoNegative(string productId, int remaining) =>
        new(false, true, productId, remaining, "Adjustment would make available quantity negative.");

    public static AdjustmentResult Succeeded(string productId, int remaining) =>
        new(true, true, productId, remaining, string.Empty);
}
