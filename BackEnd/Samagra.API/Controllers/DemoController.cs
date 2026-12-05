using Microsoft.AspNetCore.Mvc;

namespace Samagra.API.Controllers;

[ApiController]
[Route("api/demo")]
public class DemoController : ControllerBase
{
    public record DemoService(
        int Id,
        string Name,
        string Category,
        decimal Price,
        int DurationDays,
        bool IsActive,
        double Rating);

    private static readonly DemoService[] Services =
    [
        new(1, "Web Development",  "Engineering", 25000m, 30, true,  4.7),
        new(2, "Mobile App",       "Engineering", 45000m, 45, true,  4.5),
        new(3, "UI/UX Design",     "Design",      15000m, 14, true,  4.9),
        new(4, "SEO Audit",        "Marketing",    8000m,  7, true,  4.1),
        new(5, "Cloud Migration",  "DevOps",      60000m, 60, false, 4.3),
        new(6, "Logo Design",      "Design",       5000m,  5, true,  4.6),
        new(7, "Data Analytics",   "Engineering", 32000m, 21, true,  4.4),
        new(8, "Social Media Ads", "Marketing",   12000m, 30, false, 3.9)
    ];

    // GET /api/demo/services?category=Design&search=logo&activeOnly=true
    [HttpGet("services")]
    public IActionResult GetServices(
        [FromQuery] string? category = null,
        [FromQuery] string? search = null,
        [FromQuery] bool activeOnly = false)
    {
        var list = Services.AsEnumerable();

        if (!string.IsNullOrWhiteSpace(category))
            list = list.Where(s => s.Category.Equals(category, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(search))
            list = list.Where(s => s.Name.Contains(search, StringComparison.OrdinalIgnoreCase));

        if (activeOnly)
            list = list.Where(s => s.IsActive);

        return Ok(list.ToArray());
    }

    // GET /api/demo/services/3
    [HttpGet("services/{id:int}")]
    public IActionResult GetService(int id)
    {
        var match = Services.FirstOrDefault(s => s.Id == id);
        return match is null ? NotFound(new { message = $"Service {id} not found" }) : Ok(match);
    }

    // GET /api/demo/categories
    [HttpGet("categories")]
    public IActionResult GetCategories() =>
        Ok(Services.Select(s => s.Category).Distinct().Order().ToArray());

    // GET /api/demo/ping
    [HttpGet("ping")]
    public IActionResult Ping() => Ok(new { status = "ok", time = DateTimeOffset.UtcNow });
}
