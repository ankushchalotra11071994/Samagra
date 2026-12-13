// Services/Payment/Payment.API/Program.cs
//
// The service boots, validates the monolith's JWT cookie, answers /health, and
// owns its own payments database. Shipping.API/Program.cs wala hi dhancha.
//
// Schema EF migrations ka hai — Data/Migrations/ mein, aur
// `dotnet ef database update` se apply hota hai. Pehle yahan EnsureCreated()
// tha, par woh Production mein chalta hi nahi aur baad mein column add karne
// par database drop karna padta; migrations dono theek kar deti hain.

using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Payment.API.Auth;
using Payment.API.Data;
using Payment.API.Endpoints;
using Payment.API.Messaging;
using Samagra.Contracts.Orders;
using Samagra.Messaging;

var builder = WebApplication.CreateBuilder(args);

// ── Database ──────────────────────────────────────────────────────────────
// SamagraPayments — apna database, monolith ke SamagraDb se alag.
var paymentDb = builder.Configuration.GetConnectionString("Payment")
    ?? throw new InvalidOperationException("ConnectionStrings:Payment is required.");

builder.Services.AddDbContext<PaymentDbContext>(o => o.UseSqlServer(paymentDb));

// Endpoints timestamps ke liye clock inject karte hain, DateTime.UtcNow seedha nahi.
builder.Services.AddSingleton(TimeProvider.System);

// ── Auth ──────────────────────────────────────────────────────────────────
// Same token, same cookie, same role claim as the monolith. Startup fails loudly
// if the Jwt section is missing, rather than silently rejecting every request.
var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Jwt section is missing from configuration.");

if (string.IsNullOrWhiteSpace(jwt.SigningKey))
    throw new InvalidOperationException("Jwt:SigningKey is required and must match the monolith's.");

// Placeholder bhi reject karo. 32 char se lamba hone se woh har check paas kar
// jaata tha, aur jo bhi repo padh le woh apna hi Admin token sign kar sakta tha.
if (jwt.SigningKey.StartsWith("REPLACE_WITH", StringComparison.OrdinalIgnoreCase))
    throw new InvalidOperationException(
        "Jwt:SigningKey is still the placeholder. Supply the monolith's key via " +
        "Jwt__SigningKey or user-secrets.");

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
 
builder.Services.AddOpenApi();
builder.Services.AddProblemDetails();
// /health sach-much database ko chhoota hai (CanConnectAsync) — DB down ho to
// 503 aata hai, hardcoded "ok" nahi.
builder.Services.AddHealthChecks().AddDbContextCheck<PaymentDbContext>();

// ── Messaging ─────────────────────────────────────────────────────────────
// Monolith OrderPlaced ko samagra.events par bhejta hai; yeh service usko apni
// durable queue "payment.order-placed" par sunti hai. Part A mein handler sirf
// log karta hai. Broker band ho to consumer retry karta rehta hai, service
// marti nahi — /health phir bhi jawab deta hai.
builder.Services.AddRabbitMqMessaging(builder.Configuration);
builder.Services.AddSubscriber<OrderPlaced, OrderPlacedHandler>(serviceName: "payment");

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
 
app.UseAuthentication();
app.UseAuthorization();

// Anonymous on purpose: used by compose/health checks, carries no data.
// Authorized group ke bahar hai — isse aise hi rakhna.
app.MapHealthChecks("/health");

// POST /api/payments, GET /api/payments/{id} — dono [Authorize].
app.MapPaymentEndpoints();

app.Run();
