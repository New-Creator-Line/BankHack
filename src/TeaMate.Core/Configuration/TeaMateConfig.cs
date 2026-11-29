using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

// =============================================================================
// BankHack AI Copilot — C#-модель и загрузчик для config.yaml
// =============================================================================
// ВНИМАНИЕ: config.yaml — это ЕДИНСТВЕННЫЙ источник конфигурации в системе.
// Данный C#-класс является строго типизированной объектной моделью (POCO/DTO),
// в которую десериализуется config.yaml для работы компилятора, DI и IntelliSense.
// Значения свойств по умолчанию служат исключительно как страховочный fallback (fail-safe)
// на случай отсутствия ключа в YAML или для легковесных юнит-тестов в памяти.
// =============================================================================

namespace TeaMate.Core.Configuration;

/// <summary>
/// Корневой объект конфигурации. Загружается из config.yaml через TeaMateConfigLoader.
/// </summary>
public class TeaMateConfig
{
    public string Version { get; set; } = "1.0";
    public EnvironmentConfig Environment { get; set; } = new();
    public LlmConfig Llm { get; set; } = new();
    public LoadBalancerConfig LoadBalancer { get; set; } = new();
    public ResilienceConfig Resilience { get; set; } = new();
    public TelemetryConfig Telemetry { get; set; } = new();
    public SecurityConfig Security { get; set; } = new();
    public AgentConfig Agent { get; set; } = new();
    public ComplianceConfig Compliance { get; set; } = new();
}

public class ComplianceConfig
{
    public bool Fz152Mode { get; set; } = true;
    public bool EnforceOutboundLlmDlpGuard { get; set; } = true;
    public bool BlockCloudAudioFallback { get; set; } = false;
    public int VaultTtlMinutes { get; set; } = 30;
}

public class EnvironmentConfig
{
    public string Name { get; set; } = "development";
    public bool Debug { get; set; } = false;
    public string LogLevel { get; set; } = "Information";
    public string Timezone { get; set; } = "Europe/Moscow";
}

public class LlmConfig
{
    public string Provider { get; set; } = "gemini";
    public LlmProxyConfig Proxy { get; set; } = new();
    public LlmModelsConfig Models { get; set; } = new();
    public LlmParametersConfig Parameters { get; set; } = new();
    public LlmRateLimitsConfig RateLimits { get; set; } = new();
}

public class LlmProxyConfig
{
    public bool Enabled { get; set; } = false;
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/v1beta";
    public string ApiKeyEnvVar { get; set; } = "GEMINI_API_KEY";
    public string OrganizationId { get; set; } = string.Empty;
}

public class LlmModelsConfig
{
    public string ChatModel { get; set; } = "gemini-1.5-flash";
    public string FastModel { get; set; } = "gemini-1.5-flash";
    public string EmbeddingModel { get; set; } = "gemini-embedding-2";
    public string FallbackModel { get; set; } = "gemini-1.5-flash";
}

public class LlmParametersConfig
{
    public double Temperature { get; set; } = 0.2;
    public double TopP { get; set; } = 0.95;
    public int MaxTokens { get; set; } = 4096;
    public double FrequencyPenalty { get; set; } = 0.1;
    public double PresencePenalty { get; set; } = 0.0;
    public int TimeoutSeconds { get; set; } = 60;
}

public class LlmRateLimitsConfig
{
    public int Rpm { get; set; } = 60;
    public int Tpm { get; set; } = 1000000;
    public int MaxConcurrentRequests { get; set; } = 5;
}

public class LoadBalancerConfig
{
    public int MinIntervalBetweenRequestsMs { get; set; } = 250;
    public int QueueCapacity { get; set; } = 1000;
    public int NginxBurstSize { get; set; } = 40;
    public int QueueTimeoutMs { get; set; } = 30000;
    public bool EnableExecutivePriority { get; set; } = true;
}

public class ResilienceConfig
{
    public int MaxRetries { get; set; } = 3;
    public int InitialDelayMs { get; set; } = 200;
    public int MaxDelayMs { get; set; } = 4000;
    public double BackoffMultiplier { get; set; } = 2.0;
    public bool EnableJitter { get; set; } = true;
    public bool AutoRollbackOnFailure { get; set; } = true;
    public CircuitBreakerConfig CircuitBreaker { get; set; } = new();
}

public class CircuitBreakerConfig
{
    public bool Enabled { get; set; } = true;
    public int FailureThreshold { get; set; } = 5;
    public int RecoveryTimeSeconds { get; set; } = 30;
}

public class TelemetryConfig
{
    public bool Enabled { get; set; } = true;
    public double SampleRate { get; set; } = 1.0;
    public bool AlertOnSecurityViolations { get; set; } = true;
    public bool LogRollbackEvents { get; set; } = true;
    public TelemetryFinOpsConfig FinOps { get; set; } = new();
    public TelemetryEvaluationsConfig Evaluations { get; set; } = new();
}

public class TelemetryFinOpsConfig
{
    public double PromptTokenCostPer1k { get; set; } = 0.000075;
    public double CompletionTokenCostPer1k { get; set; } = 0.000300;
    public double CachedTokenCostPer1k { get; set; } = 0.00001875;
}

public class TelemetryEvaluationsConfig
{
    public bool EnableLlmAsJudge { get; set; } = true;
    public string JudgeModel { get; set; } = "nvidia/nemotron-3.5-bolt-e4b";
    public bool JudgeEnableThinking { get; set; } = false;
    public double JudgeTemperature { get; set; } = 0.0;
    public int JudgeMaxTokens { get; set; } = 220;
    public double SampleRate { get; set; } = 1.0;
    public bool EvaluateFaithfulness { get; set; } = true;
    public bool EvaluateContextSwitchAccuracy { get; set; } = true;
    public bool EvaluateFormattingAndPolicy { get; set; } = true;
}

public class SecurityConfig
{
    public bool EnforceInternalServiceAuth { get; set; } = true;
    public string InternalServiceSecretKey { get; set; } = "bankhack-internal-service-secret-token-2026";
    public bool AntiPortScanEnabled { get; set; } = true;
    public bool BlockKnownScannerUserAgents { get; set; } = true;
    public List<string> ScannerProbePathPatterns { get; set; } = new()
    {
        ".env", ".git", "wp-", "phpmyadmin", "actuator", "cgi-bin", "setup.cgi", "swagger", "console", "shell"
    };
    public List<string> KnownScannerUserAgents { get; set; } = new()
    {
        "nmap", "masscan", "nikto", "sqlmap", "zgrab", "shodan", "censys", "gobuster", "dirbuster"
    };
    public List<string> AllowedInternalIpRanges { get; set; } = new()
    {
        "127.0.0.1", "::1", "10.", "172.", "192.168."
    };
}

public class AgentConfig
{
    public string Mode { get; set; } = "autonomous_tool_calling";
    public int MaxIterations { get; set; } = 3;
    public string SystemPromptLanguage { get; set; } = "ru";

    // Параметры Multi-Step BankAiAgent (ранее были захардкожены в BankAiAgent.cs)
    public bool EnableThinking { get; set; } = false;
    public bool ThinkingFirstTurnOnly { get; set; } = true;
    public int MaxTurns { get; set; } = 6;
    public int MaxHistoryMessages { get; set; } = 10;
    public int HistoryTtlMinutes { get; set; } = 30;
    public bool EnablePromptInjectionGuard { get; set; } = true;
    public bool FastReturnOnConfirmationCard { get; set; } = false;
}

public static class TeaMateConfigLoader
{
    private static readonly IDeserializer Deserializer = new DeserializerBuilder()
        .WithNamingConvention(UnderscoredNamingConvention.Instance)
        .IgnoreUnmatchedProperties()
        .Build();

    public static TeaMateConfig Load(string? filePath = null)
    {
        var path = filePath ?? FindDefaultConfigFile();
        if (!File.Exists(path))
        {
            return new TeaMateConfig();
        }

        var yaml = File.ReadAllText(path);
        return Deserializer.Deserialize<TeaMateConfig>(yaml) ?? new TeaMateConfig();
    }

    private static string FindDefaultConfigFile()
    {
        // Поиск config.yaml в текущей папке или родительских директориях
        var current = Directory.GetCurrentDirectory();
        for (int i = 0; i < 7; i++)
        {
            var candidate = Path.Combine(current, "config.yaml");
            if (File.Exists(candidate))
                return candidate;

            var parent = Directory.GetParent(current);
            if (parent == null) break;
            current = parent.FullName;
        }

        return "config.yaml";
    }
}
