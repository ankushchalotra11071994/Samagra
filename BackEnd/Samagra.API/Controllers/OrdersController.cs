// Samagra.API/Controllers/OrdersController.cs

using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Samagra.Application.Interfaces;
using Samagra.Contracts.Orders;
using Samagra.Domain.Entities;
using Samagra.Infrastructure.Data;
using Samagra.Messaging;

namespace Samagra.API.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class OrdersController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly IAddressRepository _addresses;
    private readonly IMessageBus _bus;
    private readonly ILogger<OrdersController> _logger;

    public OrdersController(
        AppDbContext db,
        IAddressRepository addresses,
        IMessageBus bus,
        ILogger<OrdersController> logger)
    {
        _db = db;
        _addresses = addresses;
        _bus = bus;
        _logger = logger;
    }

    // Same pattern as Samagra.AI/Tools/OrderTools — the user id comes from the
    // token, never from the request body.
    private string? CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? User.FindFirstValue("uid");

    private bool IsAdmin => User.IsInRole("Admin");

    // POST /api/orders
    [HttpPost]
    public async Task<IActionResult> CreateOrder([FromBody] CreateOrderRequest request)
    {
        var userId = CurrentUserId;
        if (userId is null) return Unauthorized();

        if (request.Items is null || request.Items.Count == 0)
            return BadRequest(new { message = "Order must contain at least one item" });

        // Same product twice in one payload would skip the stock check on the
        // second row, so collapse duplicates first.
        var wanted = request.Items
            .GroupBy(i => i.ProductId)
            .Select(g => new { ProductId = g.Key, Quantity = g.Sum(x => x.Quantity) })
            .ToList();

        if (wanted.Any(i => i.Quantity < 1))
            return BadRequest(new { message = "Quantity must be at least 1" });

        // Kahan bhejna hai — request mein diya pata, warna default.
        // Dono na ho to order lena bekaar hai, kyunki ship kahin nahi kar sakte.
        var shipTo = request.AddressId is { } addressId
            ? await _addresses.GetAsync(addressId, userId)
            : await _addresses.GetDefaultAsync(userId);

        if (shipTo is null)
            return BadRequest(new
            {
                message = request.AddressId is null
                    ? "Add a shipping address before placing an order."
                    : "That address doesn't exist on your account."
            });

        // The stock check and the stock write have to see the same rows, so both
        // run inside one transaction.
        await using var tx = await _db.Database.BeginTransactionAsync();

        var ids = wanted.Select(i => i.ProductId).ToList();

        var products = await _db.Products
            .Where(p => ids.Contains(p.Id) && p.IsActive)
            .ToDictionaryAsync(p => p.Id);

        decimal total = 0;
        var orderItems = new List<OrderItem>();

        foreach (var item in wanted)
        {
            if (!products.TryGetValue(item.ProductId, out var product))
                return BadRequest(new { message = $"Product {item.ProductId} not found" });

            if (product.Stock < item.Quantity)
                return BadRequest(new { message = $"Insufficient stock for {product.Name}" });

            product.Stock -= item.Quantity;

            orderItems.Add(new OrderItem
            {
                Id        = Guid.NewGuid(),
                ProductId = item.ProductId,
                Quantity  = item.Quantity,
                UnitPrice = product.Price
            });

            total += product.Price * item.Quantity;
        }

        var order = new Order
        {
            Id          = Guid.NewGuid(),
            UserId      = userId,
            TotalAmount = total,
            Status      = OrderStatuses.Pending,
            OrderItems  = orderItems,

            // Snapshot — pata baad mein badle ya delete ho, order wahi dikhata rahega
            ShippingAddressId = shipTo.Id,
            ShipToName        = shipTo.FullName,
            ShipToPhone       = shipTo.Phone,
            ShipToLine1       = shipTo.Line1,
            ShipToLine2       = shipTo.Line2,
            ShipToCity        = shipTo.City,
            ShipToState       = shipTo.State,
            ShipToPostalCode  = shipTo.PostalCode,
            ShipToCountry     = shipTo.Country
        };

        _db.Orders.Add(order);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        // KNOWN RISK (dual write): order is committed but publish can fail -> event lost.
        // Fixed in the next phase with the Outbox pattern.
        //
        // Isliye publish try/catch mein hai: buyer ka order ban gaya hai, usko
        // 500 dena galat hoga sirf isliye ki broker down hai. Event gum hone ka
        // nishaan log mein rehta hai.
        try
        {
            await _bus.PublishAsync(new OrderPlaced(
                EventId:     Guid.NewGuid(),
                OrderId:     order.Id,
                BuyerId:     userId,
                TotalAmount: order.TotalAmount,
                Items:       orderItems
                    .Select(i => new OrderLineItem(i.ProductId, i.Quantity, i.UnitPrice))
                    .ToList(),
                OccurredAt:  DateTime.UtcNow));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Order {OrderId} committed but OrderPlaced publish failed", order.Id);
        }

        return Ok(new
        {
            order.Id,
            order.TotalAmount,
            order.Status,
            order.CreatedAt
        });
    }

    // GET /api/orders/mine — the signed-in user's own order history
    [HttpGet("mine")]
    public async Task<IActionResult> GetMine(CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (userId is null) return Unauthorized();

        var orders = await _db.Orders
            .AsNoTracking()
            .Where(o => o.UserId == userId)
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new
            {
                o.Id,
                o.TotalAmount,
                o.Status,
                o.CreatedAt,
                ItemCount = o.OrderItems.Sum(oi => oi.Quantity),
                PaymentStatus = o.Payment == null ? null : o.Payment.Status
            })
            .ToListAsync(ct);

        return Ok(orders);
    }

    // GET /api/orders/{id}
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        var userId = CurrentUserId;
        if (userId is null) return Unauthorized();

        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.OrderItems)
            .ThenInclude(oi => oi.Product)
            .Include(o => o.Payment)
            .FirstOrDefaultAsync(o => o.Id == id, ct);

        if (order is null) return NotFound();

        // A buyer may only read their own order; an admin may read any.
        if (!IsAdmin && order.UserId != userId) return NotFound();

        return Ok(new
        {
            order.Id,
            order.UserId,
            order.TotalAmount,
            order.Status,
            order.CreatedAt,
            Payment = order.Payment == null ? null : new
            {
                order.Payment.Id,
                order.Payment.Status,
                order.Payment.PaymentMethod,
                order.Payment.CardLast4,
                order.Payment.Amount,
                order.Payment.CreatedAt
            },
            ShippingAddress = order.ShipToLine1 == null ? null : new
            {
                Name       = order.ShipToName,
                Phone      = order.ShipToPhone,
                Line1      = order.ShipToLine1,
                Line2      = order.ShipToLine2,
                City       = order.ShipToCity,
                State      = order.ShipToState,
                PostalCode = order.ShipToPostalCode,
                Country    = order.ShipToCountry
            },
            Items = order.OrderItems.Select(oi => new
            {
                oi.ProductId,
                ProductName = oi.Product.Name,
                oi.Product.ImageUrl,
                oi.Quantity,
                oi.UnitPrice,
                SubTotal = oi.Quantity * oi.UnitPrice
            })
        });
    }

    // GET /api/orders?status=&page=&pageSize= — admin order management
    [HttpGet]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken ct = default)
    {
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var query = _db.Orders.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(status))
        {
            if (!OrderStatuses.IsValid(status))
                return BadRequest(new { message = $"Unknown status '{status}'" });

            query = query.Where(o => o.Status == status);
        }

        var total = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(o => o.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(o => new
            {
                o.Id,
                o.UserId,
                o.TotalAmount,
                o.Status,
                o.CreatedAt,
                ItemCount = o.OrderItems.Sum(oi => oi.Quantity),
                PaymentStatus = o.Payment == null ? null : o.Payment.Status,
                ShipToName = o.ShipToName,
                ShipToCity = o.ShipToCity
            })
            .ToListAsync(ct);

        return Ok(new { items, page, pageSize, total });
    }

    // PATCH /api/orders/{id}/status — admin moves an order along
    [HttpPatch("{id:guid}/status")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UpdateStatus(
        Guid id,
        [FromBody] UpdateOrderStatusRequest request,
        CancellationToken ct)
    {
        if (!OrderStatuses.IsValid(request.Status))
            return BadRequest(new { message = $"Unknown status '{request.Status}'" });

        var order = await _db.Orders.FirstOrDefaultAsync(o => o.Id == id, ct);
        if (order is null) return NotFound();

        if (!OrderStatuses.CanMove(order.Status, request.Status))
            return BadRequest(new
            {
                message = $"An order that is {order.Status} cannot move to {request.Status}"
            });

        order.Status = request.Status;
        await _db.SaveChangesAsync(ct);

        return Ok(new { order.Id, order.Status });
    }
}

// Status strings are stored on Order.Status as plain text (PaymentsController
// writes "CONFIRMED"/"CANCELLED" too), so the allowed set lives here.
public static class OrderStatuses
{
    public const string Pending   = "PENDING";
    public const string Confirmed = "CONFIRMED";
    public const string Shipped   = "SHIPPED";
    public const string Delivered = "DELIVERED";
    public const string Cancelled = "CANCELLED";

    public static readonly string[] All =
        [Pending, Confirmed, Shipped, Delivered, Cancelled];

    public static bool IsValid(string? status) =>
        status is not null && All.Contains(status, StringComparer.Ordinal);

    // Allowed forward moves. Delivered and Cancelled are terminal.
    private static readonly Dictionary<string, string[]> Next = new(StringComparer.Ordinal)
    {
        [Pending]   = [Confirmed, Cancelled],
        [Confirmed] = [Shipped, Cancelled],
        [Shipped]   = [Delivered],
        [Delivered] = [],
        [Cancelled] = []
    };

    public static bool CanMove(string from, string to) =>
        Next.TryGetValue(from, out var allowed) && allowed.Contains(to, StringComparer.Ordinal);
}

// Request DTOs — UserId is no longer accepted from the client, it comes from the token.
// AddressId must be one of the caller's own addresses; null means "use my default".
public record CreateOrderRequest(
    List<OrderItemRequest> Items,
    Guid? AddressId = null
);

public record OrderItemRequest(
    Guid ProductId,
    int  Quantity
);

public record UpdateOrderStatusRequest(string Status);
