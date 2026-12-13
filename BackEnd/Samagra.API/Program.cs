using System.Text;
using Azure.Identity;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.IdentityModel.Tokens;
using Samagra.Application.Interfaces;
using Samagra.Infrastructure.BulkImport;
using Samagra.Infrastructure.Data;
using Samagra.Infrastructure.Identity;
using Samagra.Infrastructure.Repositories;
using Samagra.Infrastructure.Reviews;
using Samagra.AI;
using Samagra.Messaging;
using Samagra.Outbox;
using Samagra.API.ExceptionHandlers; 
using Samagra.API.Middleware;
using samagra.API.Filters;
using Samagra.API.Seed;

var builder = WebApplication.CreateBuilder(args);

// ─── Azure Key Vault ───
// Secrets vault se aate hain, appsettings.json se nahi. Yeh provider sabse
// pehle add hota hai par config chain mein BAAD mein aata hai, isliye vault
// ki value appsettings.json ko override karti hai.
//
// Naam ka "--" automatically ":" ban jata hai (default KeyVaultSecretManager),
// matlab vault ka ConnectionStrings--Default -> ConnectionStrings:Default.
// Isliye GetConnectionString("Default") waise hi kaam karta hai - neeche ka
// koi bhi code badalna nahi pada.
//
// DefaultAzureCredential: local pe `az login`, App Service pe managed
// identity. Dono ko vault pe "Key Vault Secrets User" role chahiye.
//
// KeyVault:Uri set nahi hai to yeh skip ho jata hai - CI aur unit test
// Azure ke bina chal jate hain.
var keyVaultUri = builder.Configuration["KeyVault:Uri"];
if (!string.IsNullOrWhiteSpace(keyVaultUri))
{
    var credentialOptions = new DefaultAzureCredentialOptions();

    // Development mein managed-identity probe MAT karo. DefaultAzureCredential
    // ManagedIdentityCredential ko `az login` se PEHLE try karta hai, aur woh
    // Azure IMDS (169.254.169.254) pe call maarta hai. Laptop pe woh address
    // packet chupchap drop karta hai - connection refuse nahi hota, bas
    // SYN_SENT mein latka rehta hai - to app startup pe hi hang ho jati hai.
    // Azure ke andar yeh dono chahiye, isliye sirf local pe band karte hain.
    if (builder.Environment.IsDevelopment())
    {
        credentialOptions.ExcludeManagedIdentityCredential = true;
        credentialOptions.ExcludeWorkloadIdentityCredential = true;
    }

    builder.Configuration.AddAzureKeyVault(
        new Uri(keyVaultUri),
        new DefaultAzureCredential(credentialOptions));
}

// Add services to the container.

 var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default is not configured.");

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(connectionString));

builder.Services.AddControllers();
var jwt = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
    ?? throw new InvalidOperationException("Jwt section is missing from configuration.");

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

        // ← ये नया है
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
builder.Services.AddMemoryCache();
builder.Services.AddAuthorization();
// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();
builder.Services.AddScoped<IBuyerRepository, BuyerRepository>();
builder.Services.AddScoped<IAiUsageRecorder, AiUsageRecorder>();   // ← नई
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<ITokenService, JwtTokenService>();
builder.Services.AddScoped<IAddressRepository, AddressRepository>();
builder.Services.AddScoped<ISavedCardRepository, SavedCardRepository>();

// Reviews Cosmos DB mein hain, SQL mein nahi. Client singleton hai par
// Endpoint/Key pehli baar use pe check hote hain - bina Cosmos config ke
// baaki API chalti rehti hai.
builder.Services.AddCosmosReviews(builder.Configuration);
builder.Services.AddScoped<IAiUsageRecorder, AiUsageRecorder>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddApplicationInsightsTelemetry();
builder.Services
    .AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .ValidateDataAnnotations()
    .ValidateOnStart();
 builder.Services.AddIdentityCore<ApplicationUser>(o =>
{
    o.Password.RequiredLength = 2;
    o.User.RequireUniqueEmail = true;
    o.Lockout.MaxFailedAccessAttempts = 5;
})
.AddRoles<ApplicationRole>()
.AddEntityFrameworkStores<AppDbContext>();

builder.Services.AddSwaggerGen();
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReact", policy =>
    {
        policy.WithOrigins("http://localhost:5173")  // Vite का default port
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();                    // ← ज़रूरी
    });
});
builder.Services.AddStackExchangeRedisCache(options =>
{
    options.Configuration = builder.Configuration.GetConnectionString("Redis");
    options.InstanceName = "Samagra:";   // keys का prefix
});
builder.Services.AddHybridCache(options =>
{
    options.DefaultEntryOptions = new HybridCacheEntryOptions
    {
        Expiration = TimeSpan.FromSeconds(30),       // L2 (Redis)
        LocalCacheExpiration = TimeSpan.FromSeconds(10)  // L1 (memory)
    };
});
builder.Services.AddOutputCache();
builder.Services.AddBulkImport(builder.Configuration);
builder.Services.AddAiServices(builder.Configuration);

// RabbitMQ publisher. OrdersController isse OrderPlaced bhejta hai; Payment
// usko apni queue par sunta hai. Options ValidateOnStart ke saath bind hote
// hain, to RabbitMq section na ho to startup saaf error ke saath rukta hai.
builder.Services.AddRabbitMqMessaging(builder.Configuration);

// Transactional outbox. OrdersController ab seedha publish nahi karta — event
// order ke saath hi commit hota hai aur yeh background publisher use RabbitMQ
// tak pahunchata hai, jab tak broker le na le.
builder.Services.AddOutbox<AppDbContext>(builder.Configuration);

builder.Services.AddExceptionHandler<UnsafeInputExceptionHandler>();
builder.Services.AddExceptionHandler<AiBudgetExceptionHandler>();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();   // catch-all, सबसे आखिर में
builder.Services.AddProblemDetails();
builder.Services.AddAiServices(builder.Configuration);
builder.Services.AddControllers(options =>
{
    options.Filters.Add<ModelValidation>();
});
builder.Services
    .AddMcpServer()
    .WithHttpTransport()
    .WithTools<Samagra.AI.Mcp.OrderMcpTools>()
.WithTools<Samagra.AI.Mcp.PolicyMcpTools>();
 
var app = builder.Build();
using (var scope = app.Services.CreateScope())
{
    // Roles har environment mein chahiye; test logins sirf Development mein.
    // Users ki list Samagra.API/Seed/DevDataSeeder.cs mein hai.
    await DevDataSeeder.SeedRolesAsync(scope.ServiceProvider);

    if (app.Environment.IsDevelopment())
        await DevDataSeeder.SeedDevUsersAsync(scope.ServiceProvider);
}
// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseExceptionHandler();
// middleware में
app.UseCors("AllowReact");
app.UseHttpsRedirection();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.UseOutputCache();
 
app.MapMcp("/mcp").RequireAuthorization();

app.Run();
