using TeaMate.Core.Configuration;
using Xunit;

namespace TeaMate.Tests;

public class TeaMateConfigTests
{
    [Fact]
    public void Config_Loads_Successfully_From_Yaml_File()
    {
        // Ищем config.yaml относительно тестового запуска
        var config = TeaMateConfigLoader.Load();

        Assert.NotNull(config);
        Assert.Equal("1.0", config.Version);

        // 1. Проверка LLM параметров
        Assert.True(config.Llm.Provider is "nvidia" or "gemini");
        Assert.Equal("nvidia/nemotron-3-ultra-550b-a55b", config.Llm.Models.ChatModel);
        Assert.Equal("nvidia/nemotron-3.5-bolt-e4b", config.Llm.Models.FastModel);
        Assert.Equal("nvidia/nemotron-3.5-super-vl-120b-a12b", config.Llm.Models.FallbackModel);
        Assert.NotEqual(config.Llm.Models.ChatModel, config.Llm.Models.FallbackModel);
        Assert.Equal("nvidia/nemotron-3.5-bolt-e4b", config.Telemetry.Evaluations.JudgeModel);
        Assert.Equal("gemini-embedding-2", config.Llm.Models.EmbeddingModel);

        // 2. Проверка гиперпараметров (температура, токены)
        Assert.Equal(0.2, config.Llm.Parameters.Temperature);
        Assert.Equal(4096, config.Llm.Parameters.MaxTokens);
        Assert.Equal(0.95, config.Llm.Parameters.TopP);

        // 3. Проверка Rate Limits (расширенный RPM для автономного вызова инструментов)
        Assert.True(config.Llm.RateLimits.Rpm is >= 40 and <= 60);
        Assert.Equal(1000000, config.Llm.RateLimits.Tpm);
        Assert.Equal(5, config.Llm.RateLimits.MaxConcurrentRequests);

        // 4. Проверка устойчивости и 3 повторов
        Assert.Equal(3, config.Resilience.MaxRetries);
        Assert.True(config.Resilience.AutoRollbackOnFailure);

        // 5. Проверка параметров защиты периметра
        Assert.True(config.Security.AntiPortScanEnabled);
        Assert.True(config.Security.BlockKnownScannerUserAgents);
        Assert.NotEmpty(config.Security.ScannerProbePathPatterns);

        // 6. Проверка конфигурации автономного агента и 152-ФЗ
        Assert.Equal("autonomous_tool_calling", config.Agent.Mode);
        Assert.True(config.Compliance.Fz152Mode);
    }

    [Fact]
    public void Config_Fallback_To_Defaults_If_File_Not_Found()
    {
        var config = TeaMateConfigLoader.Load("non_existing_file_9999.yaml");

        Assert.NotNull(config);
        Assert.Equal("gemini", config.Llm.Provider);
        Assert.Equal("gemini-1.5-flash", config.Llm.Models.ChatModel);
        Assert.Equal(60, config.Llm.RateLimits.Rpm);
        Assert.Equal(0.2, config.Llm.Parameters.Temperature);
        Assert.Equal(4096, config.Llm.Parameters.MaxTokens);
        Assert.Equal(3, config.Resilience.MaxRetries);
        Assert.Equal("autonomous_tool_calling", config.Agent.Mode);
        Assert.True(config.Compliance.Fz152Mode);
    }
}
