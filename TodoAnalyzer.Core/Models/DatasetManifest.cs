
namespace TodoAnalyzer.Core.Models
{
    public class DatasetManifest
    {
        //Veri setinin genel bilgilerini tutar. Örneğin hedefimiz 30 proje ve kabul ölçütümüz en az 10 TODO/FIXME kaydı.
        public string DatasetVersion { get; set; } = "1.0";

        public DateTime CreatedAtUtc { get; set; }

        public int TargetProjectCount { get; set; } = 30;

        public int MinimumTodoFixmeCount { get; set; } = 10;

        public string Language { get; set; } = "C#";

        public int MinimumStars { get; set; } = 5;

        public int MinimumSizeKb { get; set; } = 100;

        public int MaximumSizeKb { get; set; } = 10000;

        public bool ExcludeForks { get; set; } = true;

        public int SelectedProjectCount { get; set; }

        public List<ProjectManifestEntry> Projects { get; set; } = new();

        public List<RejectedProjectEntry> RejectedProjects { get; set; } = new();

        public bool IsComplete { get; set; }

    }

    public static class RejectionReasons
    {
        // Kalıcı ret: proje sonraki çalıştırmalarda tekrar klonlanmaz.
        public const string InsufficientTodoFixme = "InsufficientTodoFixme";

        // Geçici hatalar: proje sonraki çalıştırmada yeniden denenir.
        public const string CloneFailed = "CloneFailed";
        public const string ProcessingFailed = "ProcessingFailed";
    }

    public class RejectedProjectEntry
    {
        //Taranıp veri setine alınmayan projeyi ve elenme nedenini tutar.
        public string Name { get; set; } = "";

        public string Url { get; set; } = "";

        public string Reason { get; set; } = "";

        public int TotalTodoFixme { get; set; }

        public string? Error { get; set; }

        public DateTime CheckedAtUtc { get; set; }
    }

    public class ProjectManifestEntry
    {
        //Veri setine kabul edilen tek bir projeyi temsil eder. Her proje için GitHub adresi, commit kimliği ve yorum sayıları tutulur.
        public string Name { get; set; } = "";

        public string Url { get; set; } = "";

        public string CommitSha { get; set; } = "";

        public int TodoCount { get; set; }

        public int FixmeCount { get; set; }

        public int TotalTodoFixme { get; set; }
    }
}
