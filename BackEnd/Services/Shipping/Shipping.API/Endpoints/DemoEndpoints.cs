// Services/Shipping/Shipping.API/Endpoints/DemoEndpoints.cs
//
// SIRF FRONTEND PRACTICE KE LIYE. Ye endpoints anonymous hain, isliye data
// poora banaya hua (hardcoded) hai — AspNetUsers ya Orders table ko yahan
// chhuaa nahi gaya. Asli users/orders anonymously expose karna PII leak hota.
//
// Jab React page ban jaye, ye file delete karein aur Program.cs se
// MapDemoEndpoints() hata den. Kahin aur se reference nahi hai.

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Shipping.API.Endpoints;

public record DemoUser(
    string Id,
    string FullName,
    string Email,
    string Role,
    string City,
    DateTime JoinedAt);

public record DemoOrder(
    Guid Id,
    string OrderNumber,
    string UserId,
    string UserName,
    string Status,
    decimal TotalAmount,
    int ItemCount,
    DateTime CreatedAt);

public static class DemoEndpoints
{
    public static RouteGroupBuilder MapDemoEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/demo")
            .WithTags("Demo (anonymous)")
            .AllowAnonymous();   // explicit, taaki padhne mein shak na rahe

        group.MapGet("/users", GetUsers);
        group.MapGet("/orders", GetOrders);

        return group;
    }

    /// <summary>GET /api/demo/users — optional ?role=Admin|Buyer</summary>
    private static Ok<List<DemoUser>> GetUsers([FromQuery] string? role = null)
    {
        var rows = Users.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(role))
            rows = rows.Where(u => string.Equals(u.Role, role, StringComparison.OrdinalIgnoreCase));

        return TypedResults.Ok(rows.ToList());
    }

    /// <summary>GET /api/demo/orders — optional ?status= and ?userId=</summary>
    private static Ok<List<DemoOrder>> GetOrders(
        [FromQuery] string? status = null,
        [FromQuery] string? userId = null)
    {
        var rows = Orders.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(status))
            rows = rows.Where(o => string.Equals(o.Status, status, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(userId))
            rows = rows.Where(o => o.UserId == userId);

        return TypedResults.Ok(rows.OrderByDescending(o => o.CreatedAt).ToList());
    }

    // ── Demo data ─────────────────────────────────────────────────────────
    // Fixed ids aur fixed dates: page reload par data badalta nahi, isliye
    // React mein list/filter/key debug karna aasan rehta hai.

    private static readonly DateTime Seed = new(2026, 10, 1, 9, 30, 0, DateTimeKind.Utc);

    private static readonly List<DemoUser> Users =
    [
        new("u-1001", "Ankush Chalotra", "ankush@example.com",  "Admin", "Jammu",     Seed.AddDays(-120)),
        new("u-1002", "Priya Sharma",    "priya@example.com",   "Buyer", "Pune",      Seed.AddDays(-95)),
        new("u-1003", "Rahul Verma",     "rahul@example.com",   "Buyer", "Delhi",     Seed.AddDays(-80)),
        new("u-1004", "Sneha Iyer",      "sneha@example.com",   "Buyer", "Bengaluru", Seed.AddDays(-61)),
        new("u-1005", "Imran Qureshi",   "imran@example.com",   "Buyer", "Hyderabad", Seed.AddDays(-45)),
        new("u-1006", "Meera Nair",      "meera@example.com",   "Admin", "Kochi",     Seed.AddDays(-30)),
        new("u-1007", "Vikram Singh",    "vikram@example.com",  "Buyer", "Jaipur",    Seed.AddDays(-12)),
        new("u-1008", "Fatima Khan",     "fatima@example.com",  "Buyer", "Lucknow",   Seed.AddDays(-3))
    ];

    // Status values monolith ke OrderStatuses jaise hi hain, taaki UI ka
    // StatusBadge inhe pehchan le.
    private static readonly List<DemoOrder> Orders =
    [
        new(Guid.Parse("aaaa0001-0000-4000-8000-000000000001"), "ORD-2026-0001", "u-1002", "Priya Sharma",  "DELIVERED",  2499.00m, 3, Seed.AddDays(-28)),
        new(Guid.Parse("aaaa0002-0000-4000-8000-000000000002"), "ORD-2026-0002", "u-1003", "Rahul Verma",   "SHIPPED",     899.50m, 1, Seed.AddDays(-21)),
        new(Guid.Parse("aaaa0003-0000-4000-8000-000000000003"), "ORD-2026-0003", "u-1004", "Sneha Iyer",    "CONFIRMED",  15750.00m, 5, Seed.AddDays(-14)),
        new(Guid.Parse("aaaa0004-0000-4000-8000-000000000004"), "ORD-2026-0004", "u-1002", "Priya Sharma",  "CANCELLED",   449.00m, 1, Seed.AddDays(-10)),
        new(Guid.Parse("aaaa0005-0000-4000-8000-000000000005"), "ORD-2026-0005", "u-1005", "Imran Qureshi", "PENDING",    3299.99m, 2, Seed.AddDays(-6)),
        new(Guid.Parse("aaaa0006-0000-4000-8000-000000000006"), "ORD-2026-0006", "u-1007", "Vikram Singh",  "SHIPPED",    1120.00m, 2, Seed.AddDays(-4)),
        new(Guid.Parse("aaaa0007-0000-4000-8000-000000000007"), "ORD-2026-0007", "u-1008", "Fatima Khan",   "PENDING",     675.25m, 1, Seed.AddDays(-1)),
        new(Guid.Parse("aaaa0008-0000-4000-8000-000000000008"), "ORD-2026-0008", "u-1003", "Rahul Verma",   "DELIVERED",  8999.00m, 4, Seed.AddDays(-35))
    ];
}
