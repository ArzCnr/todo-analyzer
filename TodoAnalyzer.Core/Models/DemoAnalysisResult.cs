namespace TodoAnalyzer.Core.Models
{
    // Demo uç noktasına gönderilen istek.
    public class DemoAnalysisRequest
    {
        // Örn. https://github.com/ardalis/CleanArchitecture
        public string RepositoryUrl { get; set; } = "";

        // Değerlendirilecek en fazla yorum sayısı (1-20).
        public int MaxItems { get; set; } = 5;
    }

    // Demo uç noktasının cevabı.
    // Veritabanına YAZILMAZ; yalnızca HTTP cevabı olarak döner.
    // Böylece tez sonuçları (llm_evaluations.db) hiçbir şekilde etkilenmez.
    public class DemoAnalysisResult
    {
        public string Project { get; set; } = "";
        public string RepositoryUrl { get; set; } = "";
        public string? CommitSha { get; set; }

        // Projede bulunan toplam TODO/FIXME sayısı
        public int TotalTodoFixme { get; set; }

        // Modellere gönderilen yorum sayısı (MaxItems ile sınırlı)
        public int EvaluatedCount { get; set; }

        // Tezde kullanılan istem sürümü (v2)
        public string PromptVersion { get; set; } = "";

        // İki modelin aynı kararı verdiği yorum sayıları
        public int SameCategoryCount { get; set; }
        public int SamePriorityCount { get; set; }

        public double TotalDurationSeconds { get; set; }

        public List<DemoItemResult> Items { get; set; } = new();
    }

    // Tek bir yorum ve iki modelin kararı
    public class DemoItemResult
    {
        public string Type { get; set; } = "";      // TODO veya FIXME
        public string File { get; set; } = "";
        public int Line { get; set; }
        public string Comment { get; set; } = "";

        public List<DemoModelDecision> Decisions { get; set; } = new();

        public bool SameCategory { get; set; }
        public bool SamePriority { get; set; }
    }

    // Bir modelin bir yorum için verdiği karar
    public class DemoModelDecision
    {
        public string Model { get; set; } = "";
        public bool Success { get; set; }
        public string? Category { get; set; }
        public string? Priority { get; set; }
        public string? Rationale { get; set; }
        public double DurationMs { get; set; }
        public string? Error { get; set; }
    }
}