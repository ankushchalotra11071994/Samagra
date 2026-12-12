// Services/Payment/Payment.API/Program.cs
//
// The service boots, validates the monolith's JWT cookie, answers /health, and
// owns its own payments database. Shipping.API/Program.cs wala hi dhancha.
//
// Migrations jaan boojh kar nahi hain: SamagraPayments naya database hai aur
// Development mein EnsureCreated() se ban jaata hai. Isliye `dotnet ef` is
// service par chalane ki zaroorat nahi — aur EnsureCreated aur migrations saath
// mein mix nahi karte, to baad mein migrations chahiye hon to pehle ye database
// drop karna padega.

using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Payment.API.Auth;
using Payment.API.Data;
using Payment.API.Endpoints;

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
builder.Services.AddHealthChecks();

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();

    // Migrations ke bajaye: database na ho to schema yahin ban jaata hai.
    // Production mein ye nahi chalta — wahan database pehle se bana hota hai.
    using var scope = app.Services.CreateScope();
    scope.ServiceProvider.GetRequiredService<PaymentDbContext>().Database.EnsureCreated();
}

app.UseCors("AllowReact");
app.UseAuthentication();
app.UseAuthorization();

// Anonymous on purpose: used by compose/health checks, carries no data.
app.MapGet("/health", () => Results.Ok(new
{
    service = "payment",
    status = "ok",
    utc = DateTime.UtcNow
}));

// POST /api/payments, GET /api/payments/{id} — dono [Authorize].
app.MapPaymentEndpoints();

app.Run();
