using System.Reflection;
using System.Text.Json;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace SupportDesk.SharedKernel.Outbox;

/// <summary>Finds an event class by the name saved in the outbox.</summary>
public sealed class EventTypes(IEnumerable<Assembly> assemblies)
{
    private readonly Dictionary<string, Type> _types = assemblies.Distinct()
        .SelectMany(a => a.GetTypes())
        .Where(t => !t.IsAbstract && t.IsSubclassOf(typeof(IntegrationEvent)))
        .ToDictionary(t => t.FullName!);

    public IntegrationEvent Read(OutboxMessage message) =>
        _types.TryGetValue(message.Type, out var type)
            ? (IntegrationEvent)JsonSerializer.Deserialize(message.Payload, type)!
            : throw new InvalidOperationException($"Unknown event type '{message.Type}'.");
}

/// <summary>Runs every handler even if one fails, so a broken email doesn't block an alert.</summary>
public sealed class RunAllPublisher : INotificationPublisher
{
    public async Task Publish(IEnumerable<NotificationHandlerExecutor> handlers, INotification notification, CancellationToken ct)
    {
        List<Exception>? failures = null;
        foreach (var handler in handlers)
        {
            try { await handler.HandlerCallback(notification, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested) { (failures ??= []).Add(ex); }
        }
        if (failures is not null) throw new AggregateException(failures);
    }
}

public sealed class OutboxProcessor(IServiceScopeFactory scopes, EventTypes types, TimeProvider clock, ILogger<OutboxProcessor> logger)
{
    public const int MaxAttempts = 10;
    private const int BatchSize = 10;

    /// <summary>Delivers one batch. Returns how many messages it picked up.</summary>
    public async Task<int> RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();

        // Uses the app's clock throughout, so a database clock that's a little off can't hold messages back.
        var now = clock.GetUtcNow().UtcDateTime;
        // "skip locked" lets several workers run without grabbing the same message. The lease means a
        // message comes back by itself if the worker that claimed it crashes.
        var batch = await db.Messages.FromSql($"""
            update outbox.messages set locked_until_utc = {now.AddMinutes(1)}, attempts = attempts + 1
            where id in (
                select id from outbox.messages
                where processed_at_utc is null and parked_at_utc is null
                  and next_try_at_utc <= {now} and (locked_until_utc is null or locked_until_utc < {now})
                order by occurred_at_utc
                limit {BatchSize} for update skip locked)
            returning *
            """).AsNoTracking().ToListAsync(ct);

        foreach (var message in batch.OrderBy(x => x.OccurredAtUtc)) await DeliverAsync(message, ct);
        return batch.Count;
    }

    private async Task DeliverAsync(OutboxMessage message, CancellationToken ct)
    {
        string? error = null;
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<IPublisher>().Publish(types.Read(message), ct);
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Outbox message {Id} ({Type}) failed on try {Attempt}", message.Id, message.Type, message.Attempts);
            error = ex.ToString();
        }

        await using var saveScope = scopes.CreateAsyncScope();
        var row = saveScope.ServiceProvider.GetRequiredService<PlatformDbContext>().Messages.Where(x => x.Id == message.Id);
        var now = clock.GetUtcNow().UtcDateTime;
        if (error is null)
        {
            await row.ExecuteUpdateAsync(s => s.SetProperty(x => x.ProcessedAtUtc, now).SetProperty(x => x.LockedUntilUtc, (DateTime?)null).SetProperty(x => x.LastError, (string?)null), ct);
            return;
        }

        // Wait longer each time: 4s, 8s, 16s and so on, up to an hour.
        var wait = TimeSpan.FromSeconds(Math.Min(3600, Math.Pow(2, message.Attempts + 1)));
        DateTime? parked = message.Attempts >= MaxAttempts ? now : null;
        await row.ExecuteUpdateAsync(s => s
            .SetProperty(x => x.LockedUntilUtc, (DateTime?)null)
            .SetProperty(x => x.NextTryAtUtc, now + wait)
            .SetProperty(x => x.ParkedAtUtc, parked)
            .SetProperty(x => x.LastError, error), ct);
    }
}

internal sealed class OutboxWorker(
    OutboxProcessor processor, IServiceScopeFactory scopes, NpgsqlListener listener, ILogger<OutboxWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var nextCleanup = DateTime.MinValue;
        while (!ct.IsCancellationRequested)
        {
            try
            {
                if (await processor.RunOnceAsync(ct) > 0) continue;
                if (DateTime.UtcNow > nextCleanup)
                {
                    await CleanUpAsync(ct);
                    nextCleanup = DateTime.UtcNow.AddHours(1);
                }
                await listener.WaitAsync(TimeSpan.FromSeconds(2), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                logger.LogError(ex, "Outbox worker hit a problem. Trying again shortly.");
                await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            }
        }
    }

    private async Task CleanUpAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var weekAgo = DateTime.UtcNow.AddDays(-7);
        await db.Messages.Where(x => x.ProcessedAtUtc < weekAgo).ExecuteDeleteAsync(ct);
        // Kept longer than messages, so a message can never outlive the note that it was handled.
        await db.Handled.Where(x => x.HandledAtUtc < weekAgo.AddDays(-30) && !db.Messages.Any(m => m.Id == x.EventId)).ExecuteDeleteAsync(ct);
    }
}

/// <summary>Waits for Postgres to say a new message arrived, or for the timeout.</summary>
internal sealed class NpgsqlListener(string connectionString) : IAsyncDisposable
{
    private NpgsqlConnection? _connection;

    public async Task WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        try
        {
            if (_connection is null)
            {
                _connection = new NpgsqlConnection(connectionString);
                await _connection.OpenAsync(ct);
                await using var command = new NpgsqlCommand("listen outbox", _connection);
                await command.ExecuteNonQueryAsync(ct);
                return; // Something may have arrived before we started listening, so check again now.
            }
            await _connection.WaitAsync(timeout, ct);
        }
        catch (Exception ex) when (ex is NpgsqlException or InvalidOperationException)
        {
            await DisposeAsync();
            await Task.Delay(timeout, ct);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null) await _connection.DisposeAsync();
        _connection = null;
    }
}
