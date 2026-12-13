// BuildingBlocks/Samagra.Outbox/OutboxPublisher.cs
//
// Outbox ka doosra aadha hissa: pending rows uthao, broker ko bhejo, mark karo.
//
// Do cheezein yahan zaroori hain:
//
// 1) Claim ek hi atomic statement mein hota hai. Pehle SELECT phir UPDATE karte
//    to do instance ek hi row uthaa lete aur event do baar jaata. CTE + UPDLOCK
//    se row claim hote waqt hi lock hoti hai; READPAST se doosra instance uspe
//    rukta nahi, aage ki rows le leta hai.
//
// 2) Yeh host ko kabhi nahi giraata. BackgroundService mein exception nikal
//    jaaye to poora app band ho sakta hai — aur outbox ka kaam hi reliability
//    hai, to uska crash karna sabse buri baat hogi. Isliye har tarah ki galti
//    log hoti hai aur agla poll phir bhi chalta hai.
//
// Guarantee at-least-once hai: publish ke baad aur mark ke pehle crash ho jaaye
// to lease expire hone par wahi message dobara jaayega. Duplicate consumer ke
// inbox ka kaam hai, publisher ka nahi.

using System.Text;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Samagra.Messaging;

namespace Samagra.Outbox;

public sealed class OutboxPublisher<TDbContext> : BackgroundService where TDbContext : DbContext
{
    // Claim: TOP(n) pending rows lock karo, unpe lease daalo, aur wahi rows
    // wapas do. OUTPUT inserted.* UPDATE ke baad wali values deta hai, isliye
    // LockedBy/LockedUntilUtc bhari hui aati hain.
    private const string ClaimSql = """
        WITH batch AS (
          SELECT TOP (@batchSize) * FROM [OutboxMessages] WITH (UPDLOCK, READPAST, ROWLOCK)
          WHERE ProcessedAtUtc IS NULL AND Attempts < @maxAttempts
            AND (LockedUntilUtc IS NULL OR LockedUntilUtc < SYSUTCDATETIME())
          ORDER BY OccurredAtUtc)
        UPDATE batch SET LockedUntilUtc = DATEADD(SECOND, @leaseSeconds, SYSUTCDATETIME()), LockedBy = @instanceId
        OUTPUT inserted.*;
        """;

    private const int MaxErrorLength = 2000;

    private static readonly TimeSpan CleanupInterval = TimeSpan.FromHours(1);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly OutboxOptions _options;
    private readonly TimeProvider _clock;
    private readonly ILogger<OutboxPublisher<TDbContext>> _logger;

    // Kaun sa process ne row claim ki — multiple instance debug karne ke liye.
    private readonly string _instanceId =
        $"{Environment.MachineName}/{Environment.ProcessId}".Length > 100
            ? $"{Environment.MachineName}/{Environment.ProcessId}"[..100]
            : $"{Environment.MachineName}/{Environment.ProcessId}";

    private DateTimeOffset _lastCleanup;

    public OutboxPublisher(
        IServiceScopeFactory scopeFactory,
        IOptions<OutboxOptions> options,
        TimeProvider clock,
        ILogger<OutboxPublisher<TDbContext>> logger)
    {
        _scopeFactory = scopeFactory;
        _options      = options.Value;
        _clock        = clock;
        _logger       = logger;
        _lastCleanup  = clock.GetUtcNow();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromSeconds(_options.PollingIntervalSeconds);

        _logger.LogInformation(
            "Outbox publisher started as {InstanceId} (every {Interval}s, batch {BatchSize})",
            _instanceId, _options.PollingIntervalSeconds, _options.BatchSize);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await PumpAsync(stoppingToken);

                if (_clock.GetUtcNow() - _lastCleanup >= CleanupInterval)
                {
                    await CleanupAsync(stoppingToken);
                    _lastCleanup = _clock.GetUtcNow();
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                // Database down, migration pending, kuch bhi — agle poll par phir koshish.
                _logger.LogError(ex, "Outbox poll failed; retrying in {Interval}s", _options.PollingIntervalSeconds);
            }

            try
            {
                await Task.Delay(interval, _clock, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        _logger.LogInformation("Outbox publisher stopped");
    }

    /// <summary>Ek batch claim karke publish karta hai. Har poll ka apna scope.</summary>
    private async Task PumpAsync(CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var db  = scope.ServiceProvider.GetRequiredService<TDbContext>();
        var bus = scope.ServiceProvider.GetRequiredService<IMessageBus>();

        var claimed = await db.Set<OutboxMessage>()
            .FromSqlRaw(
                ClaimSql,
                new SqlParameter("@batchSize",   _options.BatchSize),
                new SqlParameter("@maxAttempts", _options.MaxAttempts),
                new SqlParameter("@leaseSeconds", _options.LeaseSeconds),
                new SqlParameter("@instanceId",  _instanceId))
            .ToListAsync(ct);

        if (claimed.Count == 0) return;

        // OUTPUT ka order guaranteed nahi hai, isliye yahan sort karte hain —
        // ek hi order ke events usi order mein jaayein jis order mein hue.
        foreach (var message in claimed.OrderBy(m => m.OccurredAtUtc))
        {
            await PublishOneAsync(bus, message, ct);
        }

        // Ek hi SaveChanges poore batch ke liye. Beech mein crash hua to kuch
        // rows ki lease expire hoke wapas claim ho jaayengi aur dobara publish
        // hongi — at-least-once ka wahi matlab hai.
        await db.SaveChangesAsync(ct);
    }

    private async Task PublishOneAsync(IMessageBus bus, OutboxMessage message, CancellationToken ct)
    {
        try
        {
            await bus.PublishRawAsync(
                message.Type,
                Encoding.UTF8.GetBytes(message.Payload),
                message.Id.ToString(),
                ct);

            message.ProcessedAtUtc = _clock.GetUtcNow().UtcDateTime;
            message.LockedUntilUtc = null;
            message.LastError      = null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            message.Attempts++;
            message.LastError = Truncate(ex.Message, MaxErrorLength);

            // Lease turant chhod dete hain: agli poll par retry ho jaayega,
            // lease ke khatam hone ka intezaar karne ki zaroorat nahi.
            message.LockedUntilUtc = null;

            if (message.Attempts >= _options.MaxAttempts)
            {
                // Yeh row ab claim query ke WHERE se bahar hai, matlab retry band.
                // Ek hi baar CRITICAL — kyunki dobara uthayi hi nahi jaayegi.
                _logger.LogCritical(
                    ex,
                    "Outbox message stuck: {Type} {MessageId} failed {Attempts} times and will NOT be retried",
                    message.Type, message.Id, message.Attempts);
            }
            else
            {
                _logger.LogWarning(
                    ex,
                    "Outbox publish failed for {Type} {MessageId} (attempt {Attempts}/{MaxAttempts})",
                    message.Type, message.Id, message.Attempts, _options.MaxAttempts);
            }
        }
    }

    /// <summary>Publish ho chuke purane rows hata deta hai. Ghante mein ek baar kaafi hai.</summary>
    private async Task CleanupAsync(CancellationToken ct)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        var db     = scope.ServiceProvider.GetRequiredService<TDbContext>();
        var cutoff = _clock.GetUtcNow().UtcDateTime.AddDays(-_options.RetentionDays);

        var deleted = await db.Set<OutboxMessage>()
            .Where(m => m.ProcessedAtUtc != null && m.ProcessedAtUtc < cutoff)
            .ExecuteDeleteAsync(ct);

        if (deleted > 0)
            _logger.LogInformation("Outbox cleanup deleted {Deleted} processed rows older than {Cutoff:u}", deleted, cutoff);
    }

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max];
}
