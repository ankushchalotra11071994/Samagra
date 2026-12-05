// Services/Shipping/Shipping.API/Program.cs
//
// Phase 2: the service boots, validates the monolith's JWT cookie, answers
// /health, and owns its own shipments database. Consumers arrive in a later phase.

using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Shipping.API.Auth;
using Shipping.API.Data;
using Shipping.API.Endpoints;

var builder = WebApplication.CreateBuilder(args);

// ── Database ──────────────────────────────────────────────────────────────
// SamagraShipping — apna database, monolith ke SamagraDb se alag.
var shippingDb = builder.Configuration.GetConnectionString("Shipping")
    ?? throw new InvalidOperationException("ConnectionStrings:Shipping is required.");

builder.Services.AddDbContext<ShippingDbContext>(o => o.UseSqlServer(shippingDb));

// ── Auth ──────────────────────────────────────────────────────────────────
// Same token, same cookie, same role claim as the monolith. Startup fails loudly
// if the Jwt section is missing, rather than silently rejecting every request.
var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Jwt section is missing from configuration.");

if (string.IsNullOrWhiteSpace(jwt.SigningKey))
    throw new InvalidOperationException("Jwt:SigningKey is required and must match the monolith's.");

builder.Services
    .AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt.Issuer,
            ValidAudience = jwt.Audience,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
            ClockSkew = TimeSpan.FromSeconds(30)
        };

        // Token HttpOnly cookie mein aata hai, Authorization header mein nahi —
        // monolith ke Program.cs wala hi pattern.
        o.Events = new JwtBearerEvents
        {
            OnMessageReceived = context =>
            {
                if (context.Request.Cookies.TryGetValue("access_token", out var token))
                {
                    context.Token = token;
                }
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization();

// ── CORS ──────────────────────────────────────────────────────────────────
// Matches the monolith's AllowReact: credentials are required for the cookie.
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReact", policy =>
    {
        policy.WithOrigins("http://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.AddProblemDetails();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowReact");
app.UseAuthentication();
app.UseAuthorization();

// Anonymous on purpose: used by compose/health checks, carries no data.
app.MapGet("/health", () => Results.Ok(new
{
    service = "shipping",
    status = "ok",
    utc = DateTime.UtcNow
}));

// Proves the shared JWT actually validates here. Admin-only, like every
// real endpoint this service will get.
app.MapGet("/api/shipments/ping", (HttpContext http) => Results.Ok(new
{
    message = "shipping service reachable, token accepted",
    user = http.User.Identity?.Name
}))
.RequireAuthorization(policy => policy.RequireRole("Admin"));

// POST /api/shipments, GET /api/shipments — dono Admin-only.
app.MapShipmentEndpoints();

// GET /api/demo/users, GET /api/demo/orders — anonymous, hardcoded demo data.
// Frontend practice ke liye hai; React page ban jane ke baad hata dena.
app.MapDemoEndpoints();

app.Run();
