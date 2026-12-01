
namespace TodoAnalyzer.Core.Models
{
    public class LlmEvaluation
    {
        //Bir TODO/FIXME kaydının bir model ve prompt sürümüyle değerlendirilmesinin sonucu.
        //Aynı (ProjectFolder, ItemId, Model, PromptVersion) için tek satır tutulur.
        public long Id { get; set; }

        // Değerlendirme işinin kimliği (toplu çalıştırmada doldurulur).
        public string? RunId { get; set; }

        // Kaydın kimliği: Project_07 + todo_items.json içindeki Id.
        public string ProjectFolder { get; set; } = "";

        public string ProjectName { get; set; } = "";

        public int ItemId { get; set; }

        public string ItemType { get; set; } = "";

        public string FilePath { get; set; } = "";

        public int Line { get; set; }

        // Değerlendirilen yorumun metni ve modele gönderilen kod bağlamı (incelemeyi kolaylaştırmak için).
        public string CommentText { get; set; } = "";

        public string CodeContext { get; set; } = "";

        // Model ve prompt bilgisi (tekrar üretilebilirlik için).
        public string Model { get; set; } = "";

        public string? ModelDigest { get; set; }

        public string PromptVersion { get; set; } = "";

        // Sonuç. Success = false ise Category/Priority boştur; değer uydurulmaz.
        public bool Success { get; set; }

        public string? Error { get; set; }

        public string? Category { get; set; }

        public string? Priority { get; set; }

        public string? Rationale { get; set; }

        public string? RawResponse { get; set; }

        // Modele gönderilen isteğin birebir JSON metni (sistem + kullanıcı mesajı, şema, ayarlar).
        // Bu sütun eklenmeden önce kaydedilen satırlarda boştur (NULL).
        public string? RequestJson { get; set; }

        // Ollama metrikleri (milisaniye) ve token sayıları.
        public double? TotalDurationMs { get; set; }

        public double? LoadDurationMs { get; set; }

        public double? PromptEvalDurationMs { get; set; }

        public double? EvalDurationMs { get; set; }

        public int? PromptTokens { get; set; }

        public int? OutputTokens { get; set; }

        public double WallDurationMs { get; set; }

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        // Kaldığı yerden devam için kullanılan anahtar: "Project_07#12".
        public static string CreateKey(string projectFolder, int itemId)
        {
            return $"{projectFolder}#{itemId}";
        }
    }
}
