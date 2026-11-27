using System.Threading.Channels;
using Dapper;
using Microsoft.Extensions.Logging;
using Npgsql;
using TeaMate.Core.Banking;

namespace TeaMate.Core.Data;

/// <summary>
/// Асинхронный append-only приёмник журнала аудита ИБ в PostgreSQL (таблица security_audit_log, ст. 19 152-ФЗ).
/// Не блокирует обработку банковских запросов; при недоступности БД безопасно логирует предупреждение.
/// </summary>
public sealed class PostgresAuditSink : IAuditSink, IDisposable
{
    private readonly string _connectionString;
    private readonly ILogger<PostgresAuditSink>? _logger;
    private readonly Channel<SecurityAuditEntry> _channel;
    private readonly CancellationTokenSource _cts = new();
    private readonly Task _workerTask;

    public PostgresAuditSink(string connectionString, ILogger<PostgresAuditSink>? logger = null)
    {
        _connectionString = connectionString ?? throw new ArgumentNullException(nameof(connectionString));
        _logger = logger;
        _channel = Channel.CreateBounded<SecurityAuditEntry>(new BoundedChannelOptions(2000)
        {
            FullMode = BoundedChannelFullMode.DropOldest,
            SingleReader = true
        });
        _workerTask = Task.Run(ProcessQueueAsync);
    }

    public void Enqueue(SecurityAuditEntry entry)
    {
        _channel.Writer.TryWrite(entry);
    }

    private async Task ProcessQueueAsync()
    {
        const string sql = """
            INSERT INTO security_audit_log (event_id, timestamp_utc, client_id, trace_id, event_type, action, outcome, safe_details)
            VALUES (@EventId, @TimestampUtc, @ClientId, @TraceId, @EventType, @Action, @Outcome, @SafeDetails)
            ON CONFLICT (event_id) DO NOTHING;
            """;

        try
        {
            await foreach (var entry in _channel.Reader.ReadAllAsync(_cts.Token))
            {
                try
                {
                    await using var conn = new NpgsqlConnection(_connectionString);
                    await conn.OpenAsync(_cts.Token);
                    await conn.ExecuteAsync(sql, entry);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger?.LogWarning(ex, "[AuditSink] Не удалось записать событие {EventType} в PostgreSQL security_audit_log", entry.EventType);
                }
            }
        }
        catch (OperationCanceledException)
        {
            // Штатная остановка сервиса
        }
    }

    public void Dispose()
    {
        _channel.Writer.TryComplete();
        _cts.Cancel();
        try { _workerTask.Wait(TimeSpan.FromSeconds(2)); } catch { /* ignore */ }
        _cts.Dispose();
    }
}
