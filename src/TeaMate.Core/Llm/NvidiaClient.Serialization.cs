using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace TeaMate.Core.Llm;

public partial class NvidiaClient
{
    private static readonly ConditionalWeakTable<object, object> NormalizedToolsCache = new();

    private static object BuildNvidiaRequestBody(
        List<object> contents,
        object? tools,
        string? systemInstruction,
        double temperature,
        int maxOutputTokens,
        string model,
        bool enableThinking = true)
    {
        var messages = new List<object>();

        if (!string.IsNullOrWhiteSpace(systemInstruction))
        {
            messages.Add(new { role = "system", content = systemInstruction });
        }

        foreach (var c in contents)
        {
            if (c is ChatMessage typed)
            {
                messages.Add(typed);
            }
            else if (c is JsonElement el)
            {
                messages.Add(el);
            }
            else
            {
                var jsonStr = JsonSerializer.Serialize(c, Utf8JsonOptions);
                using var doc = JsonDocument.Parse(jsonStr);
                var root = doc.RootElement;

                string role = root.TryGetProperty("role", out var r) ? r.GetString() ?? "user" : "user";
                if (role == "model") role = "assistant";

                if (root.TryGetProperty("content", out var contentProp))
                {
                    if (role != "tool" && contentProp.ValueKind == JsonValueKind.Array)
                    {
                        var blocks = new List<object>();
                        foreach (var b in contentProp.EnumerateArray())
                        {
                            blocks.Add(JsonSerializer.Deserialize<object>(b.GetRawText())!);
                        }
                        messages.Add(new { role, content = blocks });
                    }
                    else
                    {
                        var contentText = contentProp.ValueKind switch
                        {
                            JsonValueKind.String => contentProp.GetString() ?? "",
                            JsonValueKind.Null or JsonValueKind.Undefined => "",
                            _ => contentProp.GetRawText()
                        };

                        var msgObj = new Dictionary<string, object>
                        {
                            ["role"] = role,
                            ["content"] = contentText
                        };
                        if (root.TryGetProperty("tool_call_id", out var tcid))
                        {
                            msgObj["tool_call_id"] = tcid.GetString() ?? "";
                        }
                        if (root.TryGetProperty("name", out var tname))
                        {
                            msgObj["name"] = tname.GetString() ?? "";
                        }
                        if (root.TryGetProperty("tool_calls", out var tcArray))
                        {
                            msgObj["tool_calls"] = JsonSerializer.Deserialize<object>(tcArray.GetRawText())!;
                        }
                        messages.Add(msgObj);
                    }
                }
                else if (root.TryGetProperty("parts", out var parts) && parts.ValueKind == JsonValueKind.Array)
                {
                    string text = "";
                    foreach (var p in parts.EnumerateArray())
                    {
                        if (p.TryGetProperty("text", out var pt))
                        {
                            text += pt.GetString();
                        }
                    }
                    messages.Add(new { role, content = text });
                }
                else
                {
                    messages.Add(new { role, content = jsonStr });
                }
            }
        }

        var body = new Dictionary<string, object>
        {
            ["model"] = model,
            ["messages"] = messages,
            ["temperature"] = temperature,
            ["top_p"] = 0.95,
            ["max_tokens"] = maxOutputTokens,
            ["stream"] = true,
            ["stream_options"] = new { include_usage = true },
            ["chat_template_kwargs"] = new
            {
                enable_thinking = enableThinking
            }
        };

        if (tools != null)
        {
            body["parallel_tool_calls"] = true;
            body["tools"] = NormalizedToolsCache.GetValue(tools, static t => NormalizeTools(t));
        }

        return body;
    }

    private static object NormalizeTools(object rawTools)
    {
        var jsonStr = JsonSerializer.Serialize(rawTools);
        using var doc = JsonDocument.Parse(jsonStr);
        var root = doc.RootElement;

        var normalized = new List<object>();

        if (root.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in root.EnumerateArray())
            {
                if (item.TryGetProperty("type", out var typeProp) && typeProp.GetString() == "function")
                {
                    normalized.Add(JsonSerializer.Deserialize<object>(item.GetRawText())!);
                }
                else if (item.TryGetProperty("functionDeclarations", out var decls) && decls.ValueKind == JsonValueKind.Array)
                {
                    foreach (var fn in decls.EnumerateArray())
                    {
                        var fnObj = JsonSerializer.Deserialize<object>(fn.GetRawText())!;
                        normalized.Add(new
                        {
                            type = "function",
                            function = fnObj
                        });
                    }
                }
                else
                {
                    normalized.Add(new
                    {
                        type = "function",
                        function = JsonSerializer.Deserialize<object>(item.GetRawText())!
                    });
                }
            }
            return normalized;
        }

        return rawTools;
    }

    private static GeminiTurnResponse ParseNvidiaTurnResponse(JsonElement json, int attempt)
    {
        string? text = null;
        string? finishReason = null;
        var allCalls = new List<GeminiFunctionCall>();
        int promptTokens = 0;
        int candidatesTokens = 0;
        int totalTokens = 0;

        if (json.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
        {
            var firstChoice = choices[0];
            if (firstChoice.TryGetProperty("message", out var msg))
            {
                if (msg.TryGetProperty("content", out var c) && c.ValueKind == JsonValueKind.String)
                {
                    text = c.GetString();
                }

                if (msg.TryGetProperty("tool_calls", out var toolCalls) && toolCalls.GetArrayLength() > 0)
                {
                    foreach (var toolItem in toolCalls.EnumerateArray())
                    {
                        var callId = toolItem.TryGetProperty("id", out var idProp) ? idProp.GetString() : null;
                        if (toolItem.TryGetProperty("function", out var fn))
                        {
                            var fnName = fn.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                            var fnArgsStr = fn.TryGetProperty("arguments", out var a) ? a.GetString() ?? "{}" : "{}";
                            try
                            {
                                using var doc = JsonDocument.Parse(fnArgsStr);
                                allCalls.Add(new GeminiFunctionCall(fnName, doc.RootElement.Clone(), callId));
                            }
                            catch { }
                        }
                    }
                }
            }

            if (firstChoice.TryGetProperty("finish_reason", out var fr))
            {
                finishReason = fr.GetString();
            }
        }

        if (json.TryGetProperty("usage", out var usage))
        {
            if (usage.TryGetProperty("prompt_tokens", out var pt)) promptTokens = pt.GetInt32();
            if (usage.TryGetProperty("completion_tokens", out var ct)) candidatesTokens = ct.GetInt32();
            if (usage.TryGetProperty("total_tokens", out var tt)) totalTokens = tt.GetInt32();
        }

        return new GeminiTurnResponse(
            IsSuccess: true,
            Text: text,
            FunctionCall: allCalls.FirstOrDefault(),
            FinishReason: finishReason ?? "stop",
            PromptTokens: promptTokens,
            CandidatesTokens: candidatesTokens,
            TotalTokens: totalTokens,
            AttemptsMade: attempt,
            ErrorMessage: null,
            FunctionCalls: allCalls.Count > 0 ? allCalls : null);
    }

    private static async Task<GeminiTurnResponse> ParseNvidiaStreamResponseAsync(
        HttpResponseMessage response,
        int attempt,
        CancellationToken ct,
        Func<string?, ValueTask>? onTextDelta = null)
    {
        var contentBuilder = new StringBuilder();
        var toolBuilders = new SortedDictionary<int, (string? Id, StringBuilder Name, StringBuilder Args)>();
        string? finishReason = null;
        int promptTokens = 0;
        int candidatesTokens = 0;
        int totalTokens = 0;

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var reader = new StreamReader(stream);

        while (!reader.EndOfStream)
        {
            ct.ThrowIfCancellationRequested();
            var line = await reader.ReadLineAsync(ct);
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                continue;

            var data = line[5..].Trim();
            if (data == "[DONE]")
                break;

            using var doc = JsonDocument.Parse(data);
            var root = doc.RootElement;

            if (root.TryGetProperty("usage", out var usage) && usage.ValueKind == JsonValueKind.Object)
            {
                if (usage.TryGetProperty("prompt_tokens", out var pt)) promptTokens = pt.GetInt32();
                if (usage.TryGetProperty("completion_tokens", out var comp)) candidatesTokens = comp.GetInt32();
                if (usage.TryGetProperty("total_tokens", out var tt)) totalTokens = tt.GetInt32();
            }

            if (root.TryGetProperty("choices", out var choices) && choices.GetArrayLength() > 0)
            {
                var ch = choices[0];
                if (ch.TryGetProperty("finish_reason", out var fr) && fr.ValueKind == JsonValueKind.String)
                {
                    finishReason = fr.GetString();
                }

                if (ch.TryGetProperty("delta", out var delta) && delta.ValueKind == JsonValueKind.Object)
                {
                    if (delta.TryGetProperty("content", out var dc) && dc.ValueKind == JsonValueKind.String)
                    {
                        var piece = dc.GetString();
                        contentBuilder.Append(piece);
                        if (onTextDelta != null && !string.IsNullOrEmpty(piece))
                        {
                            await onTextDelta(piece);
                        }
                    }

                    if (delta.TryGetProperty("tool_calls", out var dtc) && dtc.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var tc in dtc.EnumerateArray())
                        {
                            var idx = tc.TryGetProperty("index", out var idxProp) ? idxProp.GetInt32() : 0;
                            if (!toolBuilders.TryGetValue(idx, out var entry))
                            {
                                entry = (null, new StringBuilder(), new StringBuilder());
                            }

                            if (tc.TryGetProperty("id", out var idProp) && idProp.ValueKind == JsonValueKind.String)
                            {
                                entry.Id = idProp.GetString();
                            }

                            if (tc.TryGetProperty("function", out var fn))
                            {
                                if (fn.TryGetProperty("name", out var nProp) && nProp.ValueKind == JsonValueKind.String)
                                    entry.Name.Append(nProp.GetString());
                                if (fn.TryGetProperty("arguments", out var aProp) && aProp.ValueKind == JsonValueKind.String)
                                    entry.Args.Append(aProp.GetString());
                            }

                            toolBuilders[idx] = entry;
                        }
                    }
                }
            }
        }

        var text = contentBuilder.Length > 0 ? contentBuilder.ToString() : null;

        var allCalls = new List<GeminiFunctionCall>();
        foreach (var kvp in toolBuilders)
        {
            var fnName = kvp.Value.Name.ToString();
            if (string.IsNullOrWhiteSpace(fnName)) continue;

            var argsStr = kvp.Value.Args.Length > 0 ? kvp.Value.Args.ToString() : "{}";
            try
            {
                using var argDoc = JsonDocument.Parse(argsStr);
                allCalls.Add(new GeminiFunctionCall(fnName, argDoc.RootElement.Clone(), kvp.Value.Id));
            }
            catch { }
        }

        return new GeminiTurnResponse(
            IsSuccess: true,
            Text: text,
            FunctionCall: allCalls.FirstOrDefault(),
            FinishReason: finishReason ?? "stop",
            PromptTokens: promptTokens,
            CandidatesTokens: candidatesTokens,
            TotalTokens: totalTokens,
            AttemptsMade: attempt,
            ErrorMessage: null,
            FunctionCalls: allCalls.Count > 0 ? allCalls : null);
    }
}
