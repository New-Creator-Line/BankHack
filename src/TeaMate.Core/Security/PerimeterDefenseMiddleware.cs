using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using TeaMate.Core.Configuration;
using TeaMate.Core.Telemetry;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace TeaMate.Core.Security;

/// <summary>
/// Middleware защиты периметра от сканирования портов, перебора уязвимостей и бот-сканеров.
/// </summary>
public class PerimeterDefenseMiddleware
{
    private readonly RequestDelegate _next;
    private readonly TeaMateConfig _config;
    private readonly ILogger<PerimeterDefenseMiddleware> _logger;

    public PerimeterDefenseMiddleware(
        RequestDelegate next,
        TeaMateConfig config,
        ILogger<PerimeterDefenseMiddleware> logger)
    {
        _next = next;
        _config = config;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, ILangfuseClient langfuse)
    {
        var secConfig = _config.Security;
        var path = context.Request.Path.Value ?? string.Empty;
        var userAgent = context.Request.Headers.UserAgent.ToString();
        var remoteIp = context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        // 1. Проверка на сканеры портов и ботов по User-Agent (Nmap, Masscan, Nikto, Sqlmap и др.)
        if (secConfig.BlockKnownScannerUserAgents && !string.IsNullOrWhiteSpace(userAgent))
        {
            var matchedScanner = secConfig.KnownScannerUserAgents
                .FirstOrDefault(scanner => userAgent.Contains(scanner, StringComparison.OrdinalIgnoreCase));

            if (matchedScanner != null)
            {
                _logger.LogWarning("🚨 [PerimeterDefense] Заблокирован сканер портов '{Scanner}' с IP {RemoteIp}. User-Agent: {UserAgent}",
                    matchedScanner, remoteIp, userAgent);

                var traceId = langfuse.GenerateTraceId();
                _ = langfuse.LogSecurityAlertAsync(
                    traceId,
                    0,
                    "PerimeterDefense:ScannerBlocked",
                    "anti_port_scan",
                    $"Блокировка сканера {matchedScanner} с IP {remoteIp}",
                    context.RequestAborted);

                context.Response.StatusCode = (int)HttpStatusCode.NotFound;
                return;
            }
        }

        // 2. Детекция зондирования закрытых файлов и путей (Honeypot probe paths: .env, .git, phpmyadmin, actuator и т.д.)
        if (secConfig.AntiPortScanEnabled)
        {
            var matchedPattern = secConfig.ScannerProbePathPatterns
                .FirstOrDefault(pattern => path.Contains(pattern, StringComparison.OrdinalIgnoreCase));

            if (matchedPattern != null)
            {
                _logger.LogWarning("🚨 [PerimeterDefense] Заблокирована попытка поиска уязвимого пути '{Path}' с IP {RemoteIp}",
                    path, remoteIp);

                var traceId = langfuse.GenerateTraceId();
                _ = langfuse.LogSecurityAlertAsync(
                    traceId,
                    0,
                    "PerimeterDefense:ProbePathBlocked",
                    "anti_port_scan",
                    $"Попытка зондирования пути {path} (паттерн {matchedPattern}) с IP {remoteIp}",
                    context.RequestAborted);

                context.Response.StatusCode = (int)HttpStatusCode.NotFound;
                return;
            }
        }

        await _next(context);
    }
}

