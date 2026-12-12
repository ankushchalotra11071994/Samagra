// Services/Inventory/Inventory.API/Program.cs
//
// Skeleton only: service boots, exposes OpenAPI in Development, aur /health par
// jawab deta hai. Database, endpoints aur auth abhi nahi hain — Payment ki tarah
// baad ke phase mein aayenge.

var builder = WebApplication.CreateBuilder(args);

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Anonymous on purpose: used by compose/health checks, carries no data.
app.MapHealthChecks("/health");

app.Run();
