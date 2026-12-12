// Services/Payment/Payment.API/Endpoints/PaymentEndpoints.cs
//
// Monolith ke Samagra.API/Controllers/PaymentsController.cs se copy kiya hua —
// POST /api/payments aur GET /api/payments/{id}. Minimal API style Shipping ke
// ShipmentEndpoints jaisa, kyunki is service mein wahi pattern chal raha hai.
//
// Kya badla, aur kyun (sab ek hi wajah se — Payment Orders ka database nahi padh sakta):
//
//  1. Controller ka step 1-3 Orders table se order uthata tha (exist? mera hai?
//     already paid/cancelled?). Yahan amount request ke saath aata hai aur buyer
//     token se — bilkul PaymentRequested event ki tarah, jisme amount
//     "authoritative" hota hai.
//  2. Step 4 ka duplicate check yahan bhi hai, par iska asli enforcement
//     UX_Payments_OrderId_Success index karta hai (PaymentDbContext dekho).
//  3. Step 5 ISavedCardRepository se card ka owner aur expiry check karta tha.
//     Saved cards monolith ke database mein hain, isliye yahan sirf CardLast4
//     aata hai. Card ka ownership/expiry check monolith par hi rehta hai; asli
//     gateway lagne par uska token yahan aayega, PAN kabhi nahi.
//  4. Step 8 order.Status = CONFIRMED likhta tha — dusre module ki state machine
//     mein seedha likhna. Ab Payment sirf PaymentSucceeded/PaymentFailed banata
//     hai aur Orders khud decide karta hai. Publisher (Service Bus) agle phase
//     mein; abhi event log hota hai.

using System.Security.Claims;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Payment.API.Data;
using Samagra.Contracts.Payment;

namespace Payment.API.Endpoints;

// ── Request / response shapes ─────────────────────────────────────────────
// Status client se nahi aata — nayi payment hamesha PENDING se shuru hoti hai.
// BuyerId bhi body mein nahi hai: wo token se aata hai (monolith ka same niyam).

// TODO(security): OrderId aur Amount client se aate hain, aur gateway abhi
// hardcoded success hai — matlab ye endpoint kisi bhi order ka, kisi bhi amount
// ka SUCCESS payment bana sakta hai. Payment Orders ka database padh nahi sakta,
// isliye yahan verify karna mumkin bhi nahi. Asli fix messaging phase mein:
// PaymentRequested event (monolith publish karega, jo Orders padh sakta hai)
// payment banane ka EKLA rasta ban jayega, aur amount wahan se authoritative
// aayega. Tab tak POST Admin-only hai.
//
// Us gating ka ek side effect: BuyerId token se aata hai, to admin-created row
// par admin ka id chadhta hai — buyer apni us payment ko GET /{id} se padh nahi
// paayega (ownership check BuyerId par hai). Jaanbujh ke aise chhoda hai,
// kyunki ye raasta event aane par hat jaayega.
public record CreatePaymentRequest(
    Guid    OrderId,
    decimal Amount,
    string  PaymentMethod,
    string? Currency  = null,
    string? CardLast4 = null);

public record PaymentResponse(
    Guid      Id,
    Guid      OrderId,
    string    BuyerId,
    decimal   Amount,
    string    Currency,
    string    Status,
    string    PaymentMethod,
    string?   CardLast4,
    string?   ProviderReference,
    string?   FailureReason,
    DateTime  CreatedAt,
    DateTime? CompletedAt);

public static class PaymentEndpoints
{
    public static RouteGroupBuilder MapPaymentEndpoints(this IEndpointRouteBuilder routes)
    {
        // Group [Authorize] — monolith ke PaymentsController jaisa. GET par role
        // nahi: buyer apni payment padhta hai, admin kisi ki bhi.
        var group = routes.MapGroup("/api/payments")
            .WithTags("Payments")
            .RequireAuthorization();

        // POST Admin-only hai — stopgap, jab tak create karne ka rasta
        // PaymentRequested event nahi ban jaata. Dekho CreatePaymentRequest
        // ke upar ka TODO(security).
        group.MapPost("", CreateAsync).RequireAuthorization(p => p.RequireRole("Admin"));
        group.MapGet("/{id:guid}", GetByIdAsync);

        return group;
    }

    // POST /api/payments
    private static async Task<Results<Created<PaymentResponse>, ValidationProblem,
                                     UnauthorizedHttpResult, Conflict<ProblemDetails>>>
        CreateAsync(
            CreatePaymentRequest request,
            PaymentDbContext     db,
            TimeProvider         clock,
            ILoggerFactory       loggerFactory,
            ClaimsPrincipal      user,
            CancellationToken    ct)
    {
        // Buyer ka id token se — body se kabhi nahi.
        var buyerId = CurrentUserId(user);
        if (buyerId is null) return TypedResults.Unauthorized();

        if (Validate(request) is { Count: > 0 } errors)
            return TypedResults.ValidationProblem(errors);

        var currency = string.IsNullOrWhiteSpace(request.Currency)
            ? "INR"
            : request.Currency.Trim().ToUpperInvariant();

        // Duplicate payment check (controller ka step 4). Pehle padho — saaf 409
        // milta hai index violation ke bajaye. Race mein neeche wala catch bachata hai.
        if (await db.Payments.AnyAsync(
                p => p.OrderId == request.OrderId && p.Status == Domain.PaymentStatuses.Success, ct))
            return AlreadyPaid(request.OrderId);

        var now = clock.GetUtcNow().UtcDateTime;

        var payment = new Domain.Payment
        {
            Id            = Guid.NewGuid(),
            OrderId       = request.OrderId,
            BuyerId       = buyerId,
            Amount        = request.Amount,
            Currency      = currency,
            PaymentMethod = request.PaymentMethod.Trim().ToUpperInvariant(),
            CardLast4     = request.CardLast4?.Trim(),
            CreatedAt     = now
        };

        db.Payments.Add(payment);

        // Simulate gateway — real mein Razorpay/Paytm call hoga.
        // Asli gateway lagne par uska token/reference ProviderReference mein aayega, PAN kabhi nahi.
        var isSuccess = true; // abhi hardcode — baad mein gateway lagayenge

        if (isSuccess) payment.MarkSucceeded(now);
        else payment.MarkFailed("Gateway declined the charge.", now);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsUniqueViolation(ex))
        {
            // UX_Payments_OrderId_Success ne duplicate pakda — 500 ke bajaye 409.
            return AlreadyPaid(request.OrderId);
        }

        // Order.Status yahan se nahi badalta. Payment sirf batata hai kya hua;
        // CONFIRMED/CANCELLED ka faisla Orders karta hai.
        PublishOutcome(payment, loggerFactory);

        return TypedResults.Created($"/api/payments/{payment.Id}", ToResponse(payment));
    }

    // GET /api/payments/{id}
    private static async Task<Results<Ok<PaymentResponse>, NotFound, UnauthorizedHttpResult>>
        GetByIdAsync(
            Guid              id,
            PaymentDbContext  db,
            ClaimsPrincipal   user,
            CancellationToken ct)
    {
        var buyerId = CurrentUserId(user);
        if (buyerId is null) return TypedResults.Unauthorized();

        var payment = await db.Payments
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.Id == id, ct);

        if (payment is null) return TypedResults.NotFound();

        // Pehle ye check payment.Order.UserId se hota tha; ab payment.BuyerId se.
        // 403 ke bajaye 404 — dusre buyer ko row ka wajood bhi pata na chale.
        if (!IsAdmin(user) && payment.BuyerId != buyerId) return TypedResults.NotFound();

        return TypedResults.Ok(ToResponse(payment));
    }

    // ── Helpers ───────────────────────────────────────────────────────────

    // Samagra.AI/Tools/OrderTools aur PaymentsController wala hi pattern.
    private static string? CurrentUserId(ClaimsPrincipal user) =>
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("uid");

    private static bool IsAdmin(ClaimsPrincipal user) => user.IsInRole("Admin");

    /// <summary>
    /// Outcome ko contract event mein badalta hai. Service Bus publisher agle
    /// phase mein lagega — tab tak event banta hai aur log hota hai, taaki shape
    /// publisher aane se pehle hi tay ho jaye.
    /// </summary>
    private static void PublishOutcome(Domain.Payment payment, ILoggerFactory loggerFactory)
    {
        var logger = loggerFactory.CreateLogger("Payment.API.Payments");
        var completedAt = payment.CompletedAt ?? payment.CreatedAt;

        if (payment.Status == Domain.PaymentStatuses.Success)
        {
            var evt = new PaymentSucceeded(
                EventId:           Guid.NewGuid(),
                OrderId:           payment.OrderId,
                PaymentId:         payment.Id,
                Amount:            payment.Amount,
                Currency:          payment.Currency,
                Method:            payment.PaymentMethod,
                CardLast4:         payment.CardLast4,
                ProviderReference: payment.ProviderReference,
                SucceededAt:       completedAt);

            logger.LogInformation(
                "Payment {PaymentId} succeeded for order {OrderId}; would publish {Queue} (EventId {EventId})",
                evt.PaymentId, evt.OrderId, PaymentQueues.PaymentSucceeded, evt.EventId);
        }
        else
        {
            var evt = new PaymentFailed(
                EventId:   Guid.NewGuid(),
                OrderId:   payment.OrderId,
                PaymentId: payment.Id,
                Amount:    payment.Amount,
                Currency:  payment.Currency,
                Reason:    payment.FailureReason ?? "Unknown",
                FailedAt:  completedAt);

            logger.LogWarning(
                "Payment {PaymentId} failed for order {OrderId}; would publish {Queue} (EventId {EventId})",
                evt.PaymentId, evt.OrderId, PaymentQueues.PaymentFailed, evt.EventId);
        }
    }

    // SQL Server: 2627 = unique constraint, 2601 = unique index.
    private static bool IsUniqueViolation(DbUpdateException ex) =>
        ex.InnerException is SqlException { Number: 2601 or 2627 };

    private static Conflict<ProblemDetails> AlreadyPaid(Guid orderId) =>
        TypedResults.Conflict(new ProblemDetails
        {
            Title  = "Payment already done for this order",
            Detail = $"Order {orderId} already has a successful payment.",
            Status = StatusCodes.Status409Conflict
        });

    // Minimal API mein DataAnnotations automatic nahi chalte, isliye haath se.
    private static Dictionary<string, string[]> Validate(CreatePaymentRequest r)
    {
        var errors = new Dictionary<string, string[]>();

        if (r.OrderId == Guid.Empty)
            errors[nameof(r.OrderId)] = ["Must be a non-empty GUID."];

        // Amount request ke saath aata hai kyunki Orders table yahan se nahi padha
        // ja sakta, isliye yahin par iski jaanch zaroori hai.
        if (r.Amount <= 0)
            errors[nameof(r.Amount)] = ["Must be greater than zero."];

        if (string.IsNullOrWhiteSpace(r.PaymentMethod))
            errors[nameof(r.PaymentMethod)] = ["Required."];
        else if (r.PaymentMethod.Trim().Length > 20)
            errors[nameof(r.PaymentMethod)] = ["Must be 20 characters or fewer."];

        if (!string.IsNullOrWhiteSpace(r.Currency) && r.Currency.Trim().Length != 3)
            errors[nameof(r.Currency)] = ["Must be a 3-letter code, e.g. INR."];

        // Card se pay kar rahe hain to last 4 chahiye. Poora number kabhi nahi —
        // na request mein, na database mein.
        var isCard = string.Equals(r.PaymentMethod?.Trim(), "CARD", StringComparison.OrdinalIgnoreCase);
        var last4  = r.CardLast4?.Trim();

        if (isCard)
        {
            if (string.IsNullOrWhiteSpace(last4))
                errors[nameof(r.CardLast4)] = ["Required when paying by card."];
            else if (last4.Length != 4 || !last4.All(char.IsAsciiDigit))
                errors[nameof(r.CardLast4)] = ["Must be exactly 4 digits — the last 4 only, never the full number."];
        }
        else if (!string.IsNullOrWhiteSpace(last4))
        {
            errors[nameof(r.CardLast4)] = ["Only allowed when PaymentMethod is CARD."];
        }

        return errors;
    }

    private static PaymentResponse ToResponse(Domain.Payment p) => new(
        p.Id, p.OrderId, p.BuyerId, p.Amount, p.Currency, p.Status,
        p.PaymentMethod, p.CardLast4, p.ProviderReference, p.FailureReason,
        p.CreatedAt, p.CompletedAt);
}
