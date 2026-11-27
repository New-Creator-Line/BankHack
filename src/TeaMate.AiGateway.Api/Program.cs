using TeaMate.AiGateway.Api.Banking;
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

var connectionString = builder.Configuration.GetConnectionString("Postgres")
    ?? "Host=localhost;Port=5432;Database=fotoprint;Username=fotoprint;Password=fotoprint_secret";
var langfuseBaseUrl = builder.Configuration["Langfuse:BaseUrl"] ?? "http://localhost:3000";
var langfusePubKey = builder.Configuration["Langfuse:PublicKey"] ?? "pk-lf-fotoprint-local";
var langfuseSecKey = builder.Configuration["Langfuse:SecretKey"] ?? "sk-lf-fotoprint-local";

// 2. Репозиторий, балансировщик LLM и система откатов
builder.Services.AddSingleton<ITeaMateRepository>(_ => new TeaMateRepository(connectionString));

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

// 4. Langfuse Telemetry (получает строго обезличенные данные)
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
