
namespace TodoAnalyzer.Core.Llm
{
    public class OllamaEvaluationResult
    {
        //Tek bir LLM çağrısının sonucu. Başarısız çağrı da bir sonuçtur; değer uydurulmaz,
        //Success = false ve Error dolu olarak kaydedilir.
        public string Model { get; set; } = "";

        public bool Success { get; set; }

        public string? Error { get; set; }

        // Modelin kararları (yalnızca Success = true ise dolu).
        public string? Category { get; set; }

        public string? Priority { get; set; }

        public string? Rationale { get; set; }

        // Modelin ham cevabı; "model gerçekte ne dedi?" sorusu için saklanır.
        public string? RawResponse { get; set; }

        // Ollama'ya gönderilen isteğin birebir JSON metni (model, ayarlar, şema, sistem ve kullanıcı mesajı);
        // "modele gerçekte ne soruldu?" sorusu için saklanır.
        public string? RequestJson { get; set; }

        // Ollama metrikleri (nanosaniyeden milisaniyeye çevrilmiş).
        public double? TotalDurationMs { get; set; }

        public double? LoadDurationMs { get; set; }

        public double? PromptEvalDurationMs { get; set; }

        public double? EvalDurationMs { get; set; }

        public int? PromptTokens { get; set; }

        public int? OutputTokens { get; set; }

        // İsteğin gönderilmesinden cevabın okunmasına kadar geçen gerçek süre (HTTP dahil).
        public double WallDurationMs { get; set; }
    }
}
