using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace TeaMate.Core.Telemetry;

/// <summary>
/// Ограниченная очередь событий Langfuse. При переполнении старые события отбрасываются,
/// чтобы телеметрия никогда не тормозила ответ пользователю.
/// </summary>
public sealed class LangfuseIngestionQueue
{
    private readonly Channel<JsonElement> _channel = Channel.CreateBounded<JsonElement>(
        new BoundedChannelOptions(10_000) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });

    public void Enqueue(JsonElement item) => _channel.Writer.TryWrite(item);

    internal ChannelReader<JsonElement> Reader => _channel.Reader;
}

/// <summary>
/// Фоновый воркер: отправляет события Langfuse пачками (до 50 событий или раз в 1 сек).
/// </summary>
public sealed class LangfuseIngestionWorker(
    LangfuseIngestionQueue queue,
    IHttpClientFactory httpClientFactory,
    LangfuseOptions options,
    ILogger<LangfuseIngestionWorker> logger) : BackgroundService
{
    private const int MaxBatch = 50;
    private static readonly TimeSpan FlushInterval = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var http = httpClientFactory.CreateClient(nameof(LangfuseIngestionWorker));
        http.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{options.PublicKey}:{options.SecretKey}")));

        var batch = new List<JsonElement>(MaxBatch);
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await queue.Reader.WaitToReadAsync(stoppingToken)) break;

                var deadline = DateTime.UtcNow + FlushInterval;
                while (batch.Count < MaxBatch && DateTime.UtcNow < deadline)
                {
                    if (queue.Reader.TryRead(out var item))
                    {
                        batch.Add(item);
                        continue;
                    }
                    using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    waitCts.CancelAfter(deadline - DateTime.UtcNow);
                    try { await queue.Reader.WaitToReadAsync(waitCts.Token); }
                    catch (OperationCanceledException) when (!stoppingToken.IsCancellationRequested) { break; }
                }

                await FlushAsync(http, batch, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "Langfuse batch flush failed; events dropped.");
                batch.Clear();
            }
        }

        // Финальный сброс при остановке
        while (queue.Reader.TryRead(out var rest)) batch.Add(rest);
        try { await FlushAsync(http, batch, CancellationToken.None); } catch { /* best effort */ }
    }

    private async Task FlushAsync(HttpClient http, List<JsonElement> batch, CancellationToken ct)
    {
        if (batch.Count == 0) return;
        var json = JsonSerializer.Serialize(new { batch });
        batch.Clear();
        using var content = new StringContent(json, Encoding.UTF8, "application/json");
        using var resp = await http.PostAsync("api/public/ingestion", content, ct);
        if (!resp.IsSuccessStatusCode)
        {
            logger.LogDebug("Langfuse ingestion returned {StatusCode}", resp.StatusCode);
        }
    }
}
