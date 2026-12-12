// Services/Inventory/Inventory.API/Program.cs
//
// Service boot hoti hai, apna inventory database own karti hai, Development mein
// OpenAPI deti hai, aur /health par jawab deti hai. Endpoints aur auth abhi nahi
// hain — Payment ki tarah baad ke phase mein aayenge.
//
// Schema EF migrations ka hai — Data/Migrations/ mein, aur
// `dotnet ef database update` se apply hota hai. Yahan EnsureCreated() jaanbujh
// ke nahi hai: woh Production mein chalta hi nahi aur baad mein column add karne
// par database drop karna padta hai.

using Inventory.API.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// ── Database ──────────────────────────────────────────────────────────────
// SamagraInventory — apna database, monolith ke SamagraDb se alag.
var inventoryDb = builder.Configuration.GetConnectionString("Inventory")
    ?? throw new InvalidOperationException("ConnectionStrings:Inventory is required.");

builder.Services.AddDbContext<InventoryDbContext>(o => o.UseSqlServer(inventoryDb));

// Stock moves timestamps ke liye clock inject karte hain, DateTime.UtcNow seedha nahi.
builder.Services.AddSingleton(TimeProvider.System);

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

// /health sach-much database ko chhoota hai (CanConnectAsync) — DB down ho to
// 503 aata hai, hardcoded "ok" nahi.
builder.Services.AddHealthChecks().AddDbContextCheck<InventoryDbContext>();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Anonymous on purpose: used by compose/health checks, carries no data.
app.MapHealthChecks("/health");

app.Run();
