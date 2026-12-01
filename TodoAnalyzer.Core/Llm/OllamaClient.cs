
using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Llm
{
    // Yerel Ollama sunucusuna TODO değerlendirme çağrısı yapar.
    // HttpClient DI'dan gelir (AddHttpClient<OllamaClient>).
    public class OllamaClient
    {
        private const double NanosecondsPerMillisecond = 1_000_000;

        private readonly HttpClient _httpClient;
        private readonly OllamaOptions _options;

        public OllamaClient(
            HttpClient httpClient,
            IOptions<OllamaOptions> options)
        {
            _httpClient = httpClient;
            _options = options.Value;

            _httpClient.BaseAddress = new Uri(_options.BaseUrl.TrimEnd('/') + "/");
            _httpClient.Timeout = TimeSpan.FromSeconds(_options.RequestTimeoutSeconds);
        }

        // Tek bir TODO kaydını değerlendirir. İptal dışında istisna fırlatmaz;
        // başarısız çağrı Success = false olarak döner.
        public async Task<OllamaEvaluationResult> EvaluateAsync(
            string model,
            string project,
            TodoItem item,
            CancellationToken cancellationToken = default)
        {
            var request = new
            {
                model,
                stream = false,
                format = TodoEvaluationPrompt.ResponseSchema,
                options = new
                {
                    temperature = _options.Temperature,
                    seed = _options.Seed
                },
                messages = new[]
                {
                    new { role = "system", content = TodoEvaluationPrompt.SystemMessage },
                    new { role = "user", content = TodoEvaluationPrompt.BuildUserMessage(project, item) }
                }
            };

            // İstek önce metne çevrilir; aynı metin hem gönderilir hem kaydedilir.
            // Böylece veritabanındaki istek, modele giden istekle birebir aynıdır.
            // Web seçenekleri, daha önce kullanılan PostAsJsonAsync ile aynı JSON'u üretir.
            string requestJson = JsonSerializer.Serialize(request, JsonSerializerOptions.Web);

            var result = new OllamaEvaluationResult { Model = model, RequestJson = requestJson };
            var stopwatch = Stopwatch.StartNew();

            try
            {
                using var content = new StringContent(requestJson, Encoding.UTF8, "application/json");

                using var response = await _httpClient.PostAsync(
                    "api/chat",
                    content,
                    cancellationToken);

                string body = await response.Content.ReadAsStringAsync(cancellationToken);
                result.WallDurationMs = stopwatch.Elapsed.TotalMilliseconds;

                if (!response.IsSuccessStatusCode)
                {
                    return Fail(result, $"HTTP {(int)response.StatusCode}: {body}");
                }

                var chat = JsonSerializer.Deserialize<ChatResponse>(body);

                result.RawResponse = chat?.Message?.Content;
                result.TotalDurationMs = ToMilliseconds(chat?.TotalDuration);
                result.LoadDurationMs = ToMilliseconds(chat?.LoadDuration);
                result.PromptEvalDurationMs = ToMilliseconds(chat?.PromptEvalDuration);
                result.EvalDurationMs = ToMilliseconds(chat?.EvalDuration);
                result.PromptTokens = chat?.PromptEvalCount;
                result.OutputTokens = chat?.EvalCount;

                if (string.IsNullOrWhiteSpace(result.RawResponse))
                {
                    return Fail(result, "Boş model cevabı.");
                }

                var payload = JsonSerializer.Deserialize<EvaluationPayload>(result.RawResponse);

                // Şema bunu engellemeli; yine de kontrol edilir. Değer uydurulmaz.
                if (payload == null
                    || !TodoEvaluationPrompt.Categories.Contains(payload.Category)
                    || !TodoEvaluationPrompt.Priorities.Contains(payload.Priority))
                {
                    return Fail(result, "Cevap şemaya uymuyor (kategori veya öncelik geçersiz).");
                }

                result.Category = payload.Category;
                result.Priority = payload.Priority;
                result.Rationale = payload.Rationale;
                result.Success = true;

                return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // Uygulama durduruluyor; sonuç kaydedilmesin, kayıt sonra yeniden denensin.
                throw;
            }
            catch (TaskCanceledException)
            {
                result.WallDurationMs = stopwatch.Elapsed.TotalMilliseconds;
                return Fail(result, $"Zaman aşımı ({_options.RequestTimeoutSeconds} sn).");
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException)
            {
                result.WallDurationMs = stopwatch.Elapsed.TotalMilliseconds;
                return Fail(result, $"{ex.GetType().Name}: {ex.Message}");
            }
        }

        // Modelin digest ve ayrıntılarını GET /api/tags listesinden okur; model yüklü değilse null döner.
        public async Task<OllamaModelInfo?> GetModelInfoAsync(
            string model,
            CancellationToken cancellationToken = default)
        {
            var tags = await _httpClient.GetFromJsonAsync<TagsResponse>(
                "api/tags",
                cancellationToken);

            var entry = tags?.Models?.FirstOrDefault(m =>
                string.Equals(m.Name, model, StringComparison.OrdinalIgnoreCase));

            if (entry == null)
            {
                return null;
            }

            return new OllamaModelInfo
            {
                Name = entry.Name ?? model,
                Digest = entry.Digest ?? "",
                SizeBytes = entry.Size,
                Family = entry.Details?.Family,
                ParameterSize = entry.Details?.ParameterSize,
                QuantizationLevel = entry.Details?.QuantizationLevel
            };
        }

        private static OllamaEvaluationResult Fail(
            OllamaEvaluationResult result,
            string error)
        {
            result.Success = false;
            result.Error = error;
            result.Category = null;
            result.Priority = null;

            return result;
        }

        private static double? ToMilliseconds(long? nanoseconds)
        {
            return nanoseconds.HasValue
                ? nanoseconds.Value / NanosecondsPerMillisecond
                : null;
        }

        // --- Ollama'nın JSON cevaplarına karşılık gelen sınıflar ---

        private class ChatResponse
        {
            [JsonPropertyName("message")]
            public ChatMessage? Message { get; set; }

            [JsonPropertyName("total_duration")]
            public long? TotalDuration { get; set; }

            [JsonPropertyName("load_duration")]
            public long? LoadDuration { get; set; }

            [JsonPropertyName("prompt_eval_count")]
            public int? PromptEvalCount { get; set; }

            [JsonPropertyName("prompt_eval_duration")]
            public long? PromptEvalDuration { get; set; }

            [JsonPropertyName("eval_count")]
            public int? EvalCount { get; set; }

            [JsonPropertyName("eval_duration")]
            public long? EvalDuration { get; set; }
        }

        private class ChatMessage
        {
            [JsonPropertyName("content")]
            public string? Content { get; set; }
        }

        private class EvaluationPayload
        {
            [JsonPropertyName("rationale")]
            public string? Rationale { get; set; }

            [JsonPropertyName("category")]
            public string? Category { get; set; }

            [JsonPropertyName("priority")]
            public string? Priority { get; set; }
        }

        private class TagsResponse
        {
            [JsonPropertyName("models")]
            public List<TagsModel>? Models { get; set; }
        }

        private class TagsModel
        {
            [JsonPropertyName("name")]
            public string? Name { get; set; }

            [JsonPropertyName("digest")]
            public string? Digest { get; set; }

            [JsonPropertyName("size")]
            public long Size { get; set; }

            [JsonPropertyName("details")]
            public TagsModelDetails? Details { get; set; }
        }

        private class TagsModelDetails
        {
            [JsonPropertyName("family")]
            public string? Family { get; set; }

            [JsonPropertyName("parameter_size")]
            public string? ParameterSize { get; set; }

            [JsonPropertyName("quantization_level")]
            public string? QuantizationLevel { get; set; }
        }
    }
}
