// Services/Shipping/Shipping.API/Endpoints/ShipmentEndpoints.cs
//
// Phase 2: create + list. Dono Admin-only, monolith ke admin endpoints jaisa.
//
// Aage OrderConfirmed consumer bhi yahi Shipment banayega; tab create ka core
// CreateAsync mein shift kar dena, endpoint sirf uska HTTP wrapper rahega.

using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shipping.API.Data;
using Shipping.API.Domain;

namespace Shipping.API.Endpoints;

// ── Request / response shapes ─────────────────────────────────────────────
// Status client se nahi aata — naya shipment hamesha PENDING hota hai.

public record CreateShipmentRequest(
    Guid OrderId,
    string BuyerId,
    string BuyerName,
    string BuyerEmail,
    AddressDto Address,
    List<ShipmentItemDto> Items);

public record AddressDto(
    string Name,
    string Line1,
    string? Line2,
    string City,
    string State,
    string PostalCode,
    string Country,
    string Phone);

public record ShipmentItemDto(Guid ProductId, string ProductName, int Quantity);

public record ShipmentResponse(
    Guid Id,
    Guid OrderId,
    string BuyerId,
    string BuyerName,
    string BuyerEmail,
    string Status,
    string? Carrier,
    string? TrackingNumber,
    DateTime CreatedAt,
    DateTime? DispatchedAt,
    DateTime? DeliveredAt,
    AddressDto Address,
    List<ShipmentItemDto> Items);

public static class ShipmentEndpoints
{
    public static RouteGroupBuilder MapShipmentEndpoints(this IEndpointRouteBuilder routes)
    {
        var group = routes.MapGroup("/api/shipments")
            .WithTags("Shipments")
            .RequireAuthorization(policy => policy.RequireRole("Admin"));

        group.MapGet("", ListAsync);
        group.MapPost("", CreateAsync);

        return group;
    }

    /// <summary>Saare shipments, naye pehle. UI ki list isi par chalegi.</summary>
    private static async Task<Ok<List<ShipmentResponse>>> ListAsync(
        ShippingDbContext db,
        CancellationToken ct,
        [FromQuery] string? status = null)
    {
        var query = db.Shipments.AsNoTracking().Include(s => s.Items).AsQueryable();

        if (!string.IsNullOrWhiteSpace(status))
            query = query.Where(s => s.Status == status);

        var rows = await query
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync(ct);

        return TypedResults.Ok(rows.Select(ToResponse).ToList());
    }

    private static async Task<Results<Created<ShipmentResponse>, ValidationProblem, Conflict<ProblemDetails>>>
        CreateAsync(CreateShipmentRequest request, ShippingDbContext db, CancellationToken ct)
    {
        if (Validate(request) is { Count: > 0 } errors)
            return TypedResults.ValidationProblem(errors);

        // Pehle padho — saaf 409 milta hai index violation ke bajaye. Race mein
        // do parallel POST aa jaye to niche DbUpdateException wala catch bachata hai.
        if (await db.Shipments.AnyAsync(s => s.OrderId == request.OrderId, ct))
            return Conflict(request.OrderId);

        var shipment = new Shipment
        {
            OrderId    = request.OrderId,
            BuyerId    = request.BuyerId.Trim(),
            BuyerName  = request.BuyerName.Trim(),
            BuyerEmail = request.BuyerEmail.Trim(),
            Status     = ShipmentStatuses.Pending,
            Address = new ShipmentAddress
            {
                Name       = request.Address.Name.Trim(),
                Line1      = request.Address.Line1.Trim(),
                Line2      = request.Address.Line2?.Trim(),
                City       = request.Address.City.Trim(),
                State      = request.Address.State.Trim(),
                PostalCode = request.Address.PostalCode.Trim(),
                Country    = request.Address.Country.Trim(),
                Phone      = request.Address.Phone.Trim()
            },
            Items = request.Items.Select(i => new ShipmentItem
            {
                ProductId   = i.ProductId,
                ProductName = i.ProductName.Trim(),
                Quantity    = i.Quantity
            }).ToList()
        };

        db.Shipments.Add(shipment);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // Unique index ne duplicate pakda — 500 ke bajaye 409.
            return Conflict(request.OrderId);
        }

        return TypedResults.Created($"/api/shipments/{shipment.Id}", ToResponse(shipment));
    }

    // SQL Server: 2627 = unique constraint, 2601 = unique index.
    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 };

    private static Conflict<ProblemDetails> Conflict(Guid orderId) =>
        TypedResults.Conflict(new ProblemDetails
        {
            Title  = "Shipment already exists",
            Detail = $"Order {orderId} already has a shipment.",
            Status = StatusCodes.Status409Conflict
        });

    // Minimal API mein DataAnnotations automatic nahi chalte, isliye haath se.
    private static Dictionary<string, string[]> Validate(CreateShipmentRequest r)
    {
        var errors = new Dictionary<string, string[]>();

        void Require(string field, string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                errors[field] = ["Required."];
        }

        if (r.OrderId == Guid.Empty)
            errors[nameof(r.OrderId)] = ["Must be a non-empty GUID."];

        Require(nameof(r.BuyerId), r.BuyerId);
        Require(nameof(r.BuyerName), r.BuyerName);
        Require(nameof(r.BuyerEmail), r.BuyerEmail);

        if (r.Address is null)
        {
            errors[nameof(r.Address)] = ["Required."];
        }
        else
        {
            Require("Address.Name", r.Address.Name);
            Require("Address.Line1", r.Address.Line1);
            Require("Address.City", r.Address.City);
            Require("Address.State", r.Address.State);
            Require("Address.PostalCode", r.Address.PostalCode);
            Require("Address.Country", r.Address.Country);
            Require("Address.Phone", r.Address.Phone);
        }

        if (r.Items is null || r.Items.Count == 0)
        {
            errors[nameof(r.Items)] = ["At least one item is required."];
        }
        else
        {
            for (var i = 0; i < r.Items.Count; i++)
            {
                if (r.Items[i].Quantity <= 0)
                    errors[$"Items[{i}].Quantity"] = ["Must be greater than zero."];
                Require($"Items[{i}].ProductName", r.Items[i].ProductName);
            }
        }

        return errors;
    }

    private static ShipmentResponse ToResponse(Shipment s) => new(
        s.Id, s.OrderId, s.BuyerId, s.BuyerName, s.BuyerEmail,
        s.Status, s.Carrier, s.TrackingNumber,
        s.CreatedAt, s.DispatchedAt, s.DeliveredAt,
        new AddressDto(
            s.Address.Name, s.Address.Line1, s.Address.Line2, s.Address.City,
            s.Address.State, s.Address.PostalCode, s.Address.Country, s.Address.Phone),
        s.Items.Select(i => new ShipmentItemDto(i.ProductId, i.ProductName, i.Quantity)).ToList());
}
