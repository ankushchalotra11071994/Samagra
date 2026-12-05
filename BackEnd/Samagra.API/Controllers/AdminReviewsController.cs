// Samagra.API/Controllers/AdminReviewsController.cs
//
// Product reviews ka admin CRUD. Yeh data SQL mein nahi, Cosmos DB mein hai,
// isliye yahan AppDbContext nahi — IProductReviewRepository inject hota hai
// (Application ka interface). API project Azure SDK ko reference nahi karta.
//
// Poora controller Admin-only hai. Buyer ka apna "review likho" endpoint
// jaanbujh ke abhi nahi hai — woh alag kaam hai (ownership + "khareeda hai
// kya" check), aur usse yahan ghusaane se admin surface confuse hota.

using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Samagra.Application.Interfaces;
using Samagra.Domain.Entities;

namespace Samagra.API.Controllers;

[ApiController]
[Route("api/admin/reviews")]
[Authorize(Roles = "Admin")]
public class AdminReviewsController : ControllerBase
{
    private const int MaxRating = 5;
    private const int MinRating = 1;
    private const int MaxTitle  = 200;
    private const int MaxBody   = 4000;
    private const int MaxReply  = 2000;

    private readonly IProductReviewRepository _reviews;

    public AdminReviewsController(IProductReviewRepository reviews) => _reviews = reviews;

    // GET /api/admin/reviews?productId=...&status=PUBLISHED&limit=50
    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] Guid? productId,
        [FromQuery] string? status,
        [FromQuery] int limit = 50,
        CancellationToken ct = default)
    {
        if (status is not null && !ReviewStatuses.IsValid(status))
            return BadRequest(new { message = $"status must be one of: {string.Join(", ", ReviewStatuses.All)}" });

        var reviews = await _reviews.ListAsync(productId, status, limit, ct);
        return Ok(reviews.Select(Dto));
    }

    // GET /api/admin/reviews/{id}?productId=...
    //
    // productId query mein chahiye kyunki Cosmos ka point read partition key
    // ke bina nahi hota. Uske bina poore container mein dhoondna padta, jo
    // ek single row ke liye bekaar kharcha hai.
    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(
        Guid id,
        [FromQuery] Guid productId,
        CancellationToken ct)
    {
        if (productId == Guid.Empty)
            return BadRequest(new { message = "productId is required (it is the partition key)" });

        var review = await _reviews.GetAsync(id, productId, ct);
        return review is null ? NotFound() : Ok(Dto(review));
    }

    // GET /api/admin/reviews/summary/{productId} — count + average
    [HttpGet("summary/{productId:guid}")]
    public async Task<IActionResult> Summary(Guid productId, CancellationToken ct)
    {
        var (count, average) = await _reviews.GetRatingSummaryAsync(productId, ct);
        return Ok(new { productId, publishedCount = count, averageRating = average });
    }

    // POST /api/admin/reviews
    [HttpPost]

    public async Task<IActionResult> Create([FromBody] SaveReviewRequest request, CancellationToken ct)
    {
        if (Validate(request, out var error)) return BadRequest(new { message = error });

        var review = new ProductReview
        {
            Id         = Guid.NewGuid(),
            ProductId  = request.ProductId,
            UserId     = request.UserId?.Trim()   ?? string.Empty,
            UserName   = request.UserName?.Trim() ?? string.Empty,
            Rating     = request.Rating,
            Title      = request.Title!.Trim(),
            Body       = request.Body!.Trim(),
            Status     = request.Status ?? ReviewStatuses.Pending,
            AdminReply = string.IsNullOrWhiteSpace(request.AdminReply) ? null : request.AdminReply.Trim(),
            CreatedAt  = DateTime.UtcNow
        };

        var created = await _reviews.CreateAsync(review, ct);

        return CreatedAtAction(
            nameof(GetById),
            new { id = created.Id, productId = created.ProductId },
            Dto(created));
    }

    // PUT /api/admin/reviews/{id}
    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] SaveReviewRequest request,
        CancellationToken ct)
    {
        if (Validate(request, out var error)) return BadRequest(new { message = error });

        var existing = await _reviews.GetAsync(id, request.ProductId, ct);
        if (existing is null) return NotFound();

        // CreatedAt / UserId / ProductId wahi rehte hain — edit history ya
        // ownership badalna admin ka kaam nahi, aur ProductId partition key
        // hai: usse badalne ka matlab document ko dusri partition mein le
        // jaana, jo Cosmos mein delete + insert hota hai, update nahi.
        existing.Rating     = request.Rating;
        existing.Title      = request.Title!.Trim();
        existing.Body       = request.Body!.Trim();
        existing.Status     = request.Status ?? existing.Status;
        existing.AdminReply = string.IsNullOrWhiteSpace(request.AdminReply) ? null : request.AdminReply.Trim();
        existing.UpdatedAt  = DateTime.UtcNow;

        var updated = await _reviews.ReplaceAsync(existing, ct);
        return updated is null ? NotFound() : Ok(Dto(updated));
    }

    // PATCH /api/admin/reviews/{id}/status — moderation ka asli kaam
    [HttpPatch("{id:guid}/status")]
    public async Task<IActionResult> SetStatus(
        Guid id,
        [FromBody] SetReviewStatusRequest request,
        CancellationToken ct)
    {
        if (request.ProductId == Guid.Empty)
            return BadRequest(new { message = "productId is required (it is the partition key)" });

        if (!ReviewStatuses.IsValid(request.Status))
            return BadRequest(new { message = $"status must be one of: {string.Join(", ", ReviewStatuses.All)}" });

        var existing = await _reviews.GetAsync(id, request.ProductId, ct);
        if (existing is null) return NotFound();

        existing.Status    = request.Status!;
        existing.UpdatedAt = DateTime.UtcNow;

        var updated = await _reviews.ReplaceAsync(existing, ct);
        return updated is null ? NotFound() : Ok(Dto(updated));
    }

    // DELETE /api/admin/reviews/{id}?productId=...
    //
    // Yeh hard delete hai. Product/Category soft-delete karte hain kyunki
    // unka FK purane orders mein hai; review ko koi reference nahi karta,
    // aur spam ko "IsActive = false" karke rakhne ka koi fayda nahi.
    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(
        Guid id,
        [FromQuery] Guid productId,
        CancellationToken ct)
    {
        if (productId == Guid.Empty)
            return BadRequest(new { message = "productId is required (it is the partition key)" });

        var deleted = await _reviews.DeleteAsync(id, productId, ct);
        return deleted ? NoContent() : NotFound();
    }

    // ── helpers ─────────────────────────────────────────────────────────

    /// <summary>true = kuch galat hai (error set ho gaya).</summary>
    private static bool Validate(SaveReviewRequest r, out string error)
    {
        error = string.Empty;

        if (r.ProductId == Guid.Empty)                    error = "productId is required";
        else if (r.Rating is < MinRating or > MaxRating)   error = $"rating must be between {MinRating} and {MaxRating}";
        else if (string.IsNullOrWhiteSpace(r.Title))       error = "title is required";
        else if (r.Title.Length > MaxTitle)                error = $"title must be {MaxTitle} characters or fewer";
        else if (string.IsNullOrWhiteSpace(r.Body))        error = "body is required";
        else if (r.Body.Length > MaxBody)                  error = $"body must be {MaxBody} characters or fewer";
        else if (r.AdminReply?.Length > MaxReply)          error = $"adminReply must be {MaxReply} characters or fewer";
        else if (r.Status is not null && !ReviewStatuses.IsValid(r.Status))
            error = $"status must be one of: {string.Join(", ", ReviewStatuses.All)}";

        return error.Length > 0;
    }

    private static object Dto(ProductReview r) => new
    {
        r.Id,
        r.ProductId,
        r.UserId,
        r.UserName,
        r.Rating,
        r.Title,
        r.Body,
        r.Status,
        r.AdminReply,
        r.CreatedAt,
        r.UpdatedAt
    };
}

public record SaveReviewRequest(
    Guid    ProductId,
    int     Rating,
    string? Title,
    string? Body,
    string? UserId     = null,
    string? UserName   = null,
    string? Status     = null,
    string? AdminReply = null);

public record SetReviewStatusRequest(Guid ProductId, string? Status);
