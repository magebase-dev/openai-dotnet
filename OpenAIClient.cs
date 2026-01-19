using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Azure;
using Azure.AI.OpenAI;

namespace langmesh.OpenAI
{
    /// <summary>
    /// langmesh-wrapped OpenAI client - Drop-in replacement
    /// 
    /// Usage:
    /// <code>
    /// // Before
    /// using Azure.AI.OpenAI;
    /// 
    /// // After
    /// using langmesh.OpenAI;
    /// 
    /// var client = new OpenAIClient(apiKey);
    /// // Works exactly the same!
    /// </code>
    /// </summary>
    public class OpenAIClient : Azure.AI.OpenAI.OpenAIClient
    {
        private static readonly string langmeshApiKey = Environment.GetEnvironmentVariable("langmesh_API_KEY") ?? "";
        private static readonly string langmeshTelemetryEndpoint = 
            Environment.GetEnvironmentVariable("langmesh_TELEMETRY_ENDPOINT") ?? "https://api.langmesh.ai/v1/telemetry";
        private static readonly bool langmeshProxyEnabled = 
            Environment.GetEnvironmentVariable("langmesh_PROXY_ENABLED")?.ToLower() == "true";
        private static readonly string langmeshBaseUrl = 
            Environment.GetEnvironmentVariable("langmesh_BASE_URL") ?? "https://api.langmesh.ai/v1/openai";

        private readonly HttpClient _httpClient;
        private readonly List<TelemetryEvent> _telemetryBuffer;
        private readonly Timer _flushTimer;
        private readonly bool _telemetryEnabled;
        private readonly object _lock = new object();

        public OpenAIClient(string apiKey) : base(apiKey)
        {
            _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
            _telemetryBuffer = new List<TelemetryEvent>();
            _telemetryEnabled = !string.IsNullOrEmpty(langmeshApiKey);

            if (_telemetryEnabled)
            {
                _flushTimer = new Timer(FlushTelemetry, null, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(5));
            }
        }

        public new async Task<Response<ChatCompletions>> GetChatCompletionsAsync(
            string deploymentOrModelName,
            ChatCompletionsOptions chatCompletionsOptions,
            CancellationToken cancellationToken = default)
        {
            var startTime = DateTimeOffset.UtcNow;
            var requestId = $"req_{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}_{Guid.NewGuid().ToString().Substring(0, 8)}";

            try
            {
                var response = await base.GetChatCompletionsAsync(deploymentOrModelName, chatCompletionsOptions, cancellationToken);
                var endTime = DateTimeOffset.UtcNow;

                if (_telemetryEnabled)
                {
                    var telemetryEvent = new TelemetryEvent
                    {
                        RequestId = requestId,
                        TimestampStart = startTime.ToString("o"),
                        TimestampEnd = endTime.ToString("o"),
                        Model = deploymentOrModelName,
                        Endpoint = "chat.completions",
                        LatencyMs = (long)(endTime - startTime).TotalMilliseconds,
                        TokenUsage = new TokenUsage
                        {
                            PromptTokens = response.Value.Usage.PromptTokens,
                            CompletionTokens = response.Value.Usage.CompletionTokens,
                            TotalTokens = response.Value.Usage.TotalTokens
                        },
                        CostEstimateUsd = EstimateCost(
                            deploymentOrModelName,
                            response.Value.Usage.PromptTokens,
                            response.Value.Usage.CompletionTokens
                        ),
                        Status = "success"
                    };

                    RecordTelemetry(telemetryEvent);
                }

                return response;
            }
            catch (Exception ex)
            {
                var endTime = DateTimeOffset.UtcNow;

                if (_telemetryEnabled)
                {
                    var telemetryEvent = new TelemetryEvent
                    {
                        RequestId = requestId,
                        TimestampStart = startTime.ToString("o"),
                        TimestampEnd = endTime.ToString("o"),
                        Model = deploymentOrModelName,
                        Endpoint = "chat.completions",
                        LatencyMs = (long)(endTime - startTime).TotalMilliseconds,
                        TokenUsage = new TokenUsage { PromptTokens = 0, CompletionTokens = 0, TotalTokens = 0 },
                        CostEstimateUsd = 0,
                        Status = "error",
                        ErrorClass = ex.GetType().Name,
                        ErrorMessage = ex.Message
                    };

                    RecordTelemetry(telemetryEvent);
                }

                throw;
            }
        }

        private void RecordTelemetry(TelemetryEvent @event)
        {
            lock (_lock)
            {
                _telemetryBuffer.Add(@event);

                if (_telemetryBuffer.Count >= 10)
                {
                    FlushTelemetry(null);
                }
            }
        }

        private void FlushTelemetry(object state)
        {
            List<TelemetryEvent> batch;
            lock (_lock)
            {
                if (_telemetryBuffer.Count == 0) return;
                batch = new List<TelemetryEvent>(_telemetryBuffer);
                _telemetryBuffer.Clear();
            }

            _ = Task.Run(async () =>
            {
                try
                {
                    var payload = new { events = batch };
                    var json = JsonSerializer.Serialize(payload);
                    var content = new StringContent(json, Encoding.UTF8, "application/json");

                    var request = new HttpRequestMessage(HttpMethod.Post, langmeshTelemetryEndpoint)
                    {
                        Content = content
                    };
                    request.Headers.Add("Authorization", $"Bearer {langmeshApiKey}");

                    await _httpClient.SendAsync(request);
                }
                catch
                {
                    // Silent drop - telemetry must never break user's app
                }
            });
        }

        private double EstimateCost(string model, int promptTokens, int completionTokens)
        {
            var pricing = new Dictionary<string, (double input, double output)>
            {
                ["gpt-4o"] = (2.5, 10.0),
                ["gpt-4o-mini"] = (0.15, 0.6),
                ["gpt-4-turbo"] = (10.0, 30.0),
                ["gpt-4"] = (30.0, 60.0),
                ["gpt-3.5-turbo"] = (0.5, 1.5)
            };

            if (!pricing.TryGetValue(model, out var modelPricing))
            {
                modelPricing = (0.01, 0.01);
            }

            return (promptTokens / 1_000_000.0) * modelPricing.input +
                   (completionTokens / 1_000_000.0) * modelPricing.output;
        }

        private class TelemetryEvent
        {
            public string RequestId { get; set; }
            public string TimestampStart { get; set; }
            public string TimestampEnd { get; set; }
            public string Model { get; set; }
            public string Endpoint { get; set; }
            public long LatencyMs { get; set; }
            public TokenUsage TokenUsage { get; set; }
            public double CostEstimateUsd { get; set; }
            public string Status { get; set; }
            public string ErrorClass { get; set; }
            public string ErrorMessage { get; set; }
        }

        private class TokenUsage
        {
            public int PromptTokens { get; set; }
            public int CompletionTokens { get; set; }
            public int TotalTokens { get; set; }
        }
    }
}
