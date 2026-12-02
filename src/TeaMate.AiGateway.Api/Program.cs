using TeaMate.AiGateway.Api.Banking;
using TeaMate.Core.Banking;
using TeaMate.Core.Configuration;
using TeaMate.Core.Data;
using TeaMate.Core.Llm;
using TeaMate.Core.Privacy;
using TeaMate.Core.Resilience;
using TeaMate.Core.Security;
using TeaMate.Core.Telemetry;

var builder = WebApplication.CreateBuilder(args);

// 1. Загрузка единого конфигурационного манифеста config.yaml
var appConfig = TeaMateConfigLoader.Load();
builder.Services.AddSingleton(appConfig);

// Дефолтные dev-креды допустимы только в Development; в остальных окружениях — обязательная конфигурация
string Required(string key, string devDefault) =>
    builder.Configuration[key] is { Length: > 0 } v ? v
    : builder.Environment.IsDevelopment() ? devDefault
    : throw new InvalidOperationException($"Не задан обязательный параметр конфигурации '{key}'.");

var connectionString = Required("ConnectionStrings:Postgres",
    "Host=localhost;Port=5432;Database=bankhack;Username=bankhack;Password=bankhack_secret");
var langfuseBaseUrl = builder.Configuration["Langfuse:BaseUrl"] ?? "http://localhost:3000";
var langfusePubKey = Required("Langfuse:PublicKey", "pk-lf-bankhack-local");
var langfuseSecKey = Required("Langfuse:SecretKey", "sk-lf-bankhack-local");

// 2. Балансировщик LLM и система повторов

var lbOptions = new LoadBalancerOptions
{
    MaxConcurrentRequests = appConfig.Llm.RateLimits.MaxConcurrentRequests,
    MaxRequestsPerMinute = appConfig.Llm.RateLimits.Rpm,
    MinIntervalBetweenRequestsMs = appConfig.LoadBalancer.MinIntervalBetweenRequestsMs,
    QueueCapacity = appConfig.LoadBalancer.QueueCapacity
};
builder.Services.AddSingleton<ILlmLoadBalancer>(sp => new LlmLoadBalancer(
    lbOptions,
    sp.GetService<ILogger<LlmLoadBalancer>>(),
    sp.GetService<ILangfuseClient>()));
builder.Services.AddSingleton<IRollbackManager, RollbackManager>();

// 3. Исходящий Fail-Closed DLP барьер (152-ФЗ) на уровне HttpClient -> внешней LLM
var llmTimeout = TimeSpan.FromSeconds(Math.Max(90, appConfig.Llm.Parameters.TimeoutSeconds));
static SocketsHttpHandler CreateLlmSocketsHandler() => new()
{
    PooledConnectionLifetime = TimeSpan.FromMinutes(2),
    PooledConnectionIdleTimeout = TimeSpan.FromSeconds(25),
    KeepAlivePingPolicy = HttpKeepAlivePingPolicy.Always,
    KeepAlivePingDelay = TimeSpan.FromSeconds(15),
    KeepAlivePingTimeout = TimeSpan.FromSeconds(10),
    ConnectTimeout = TimeSpan.FromSeconds(15)
};

builder.Services.AddTransient(sp => new OutboundLlmDlpGuardHandler(
    enabled: appConfig.Compliance.Fz152Mode && appConfig.Compliance.EnforceOutboundLlmDlpGuard,
    logger: sp.GetService<ILogger<OutboundLlmDlpGuardHandler>>()));

builder.Services.AddHttpClient("NvidiaHttpClient", c => c.Timeout = llmTimeout)
    .ConfigurePrimaryHttpMessageHandler(CreateLlmSocketsHandler)
    .AddHttpMessageHandler<OutboundLlmDlpGuardHandler>();

builder.Services.AddSingleton<NvidiaClient>(sp => new NvidiaClient(
    sp.GetRequiredService<IHttpClientFactory>().CreateClient("NvidiaHttpClient"),
    sp.GetRequiredService<TeaMateConfig>(),
    sp.GetRequiredService<ILlmLoadBalancer>(),
    sp.GetRequiredService<IRollbackManager>(),
    sp.GetService<ILangfuseClient>(),
    sp.GetService<ILogger<NvidiaClient>>()));
builder.Services.AddSingleton<ILlmClient>(sp => sp.GetRequiredService<NvidiaClient>());
builder.Services.AddSingleton<INvidiaClient>(sp => sp.GetRequiredService<NvidiaClient>());
builder.Services.AddSingleton<IGeminiClient>(sp => sp.GetRequiredService<NvidiaClient>());

// 4. Langfuse Telemetry (получает строго обезличенные данные; отправка пачками в фоне)
builder.Services.AddSingleton<LangfuseIngestionQueue>();
builder.Services.AddHttpClient(nameof(LangfuseIngestionWorker), c => c.Timeout = TimeSpan.FromSeconds(10));
builder.Services.AddHostedService<LangfuseIngestionWorker>();
builder.Services.AddHttpClient<ILangfuseClient, LangfuseClient>();
builder.Services.AddSingleton(new LangfuseOptions
{
    BaseUrl = langfuseBaseUrl,
    PublicKey = langfusePubKey,
    SecretKey = langfuseSecKey,
    Enabled = true,
    PromptTokenCostPer1k = appConfig.Telemetry.FinOps.PromptTokenCostPer1k,
    CompletionTokenCostPer1k = appConfig.Telemetry.FinOps.CompletionTokenCostPer1k,
    CachedTokenCostPer1k = appConfig.Telemetry.FinOps.CachedTokenCostPer1k
});

builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping;
});

// 5. Прямой контур бизнес-банка ИП (Zero-PII Vault + MockBankService + PostgresAuditSink + Multi-Step BankAiAgent)
builder.Services.AddBusinessBankServices(appConfig.Compliance.VaultTtlMinutes, connectionString);

var app = builder.Build();

// Защита периметра от сканеров портов и бот-сканеров
app.UseMiddleware<PerimeterDefenseMiddleware>();

// Изолированная демо-песочница на каждое устройство/браузер (X-Demo-Sandbox)
app.Use(async (ctx, next) =>
{
    var sandboxId = ctx.Request.Headers["X-Demo-Sandbox"].FirstOrDefault();
    using (DemoSandboxContext.Use(sandboxId))
    {
        await next();
    }
});

// Healthcheck
app.MapGet("/health", () => Results.Ok(new
{
    status = "healthy",
    service = "BankHack.AiGateway.Api",
    compliance = "152-FZ Zero-PII-to-LLM",
    version = "2.0.0",
    timestamp = DateTime.UtcNow
}));

// Банковские и 152-ФЗ эндпоинты (/api/bank/* и /api/privacy/*)
app.MapBankEndpoints();

app.Run();
