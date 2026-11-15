
namespace TodoAnalyzer.Core.Models
{
    public class EvaluationJob
    {
        //Tek bir toplu LLM değerlendirme isteğini temsil eder. Sonuç satırlarındaki RunId bu Id'dir.
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        // Değerler toplama işleriyle aynı olduğu için aynı enum kullanılır.
        public CollectionJobStatus Status { get; set; } = CollectionJobStatus.Queued;

        public string PromptVersion { get; set; } = "";

        // Virgülle ayrılmış model listesi (ör. "qwen2.5-coder:7b,llama3.1:latest").
        public string Models { get; set; } = "";

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

        public DateTime? StartedAtUtc { get; set; }

        public DateTime? CompletedAtUtc { get; set; }

        // İlerleme: Total = kayıt sayısı x model sayısı.
        public int Total { get; set; }

        public int Processed { get; set; }

        public int Skipped { get; set; }

        public int Succeeded { get; set; }

        public int Failed { get; set; }

        // O an çalışan model.
        public string? CurrentModel { get; set; }

        public string? ResultMessage { get; set; }

        public string? Error { get; set; }
    }
}
