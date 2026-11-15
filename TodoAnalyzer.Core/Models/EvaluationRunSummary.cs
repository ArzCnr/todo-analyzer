
namespace TodoAnalyzer.Core.Models
{
    public class EvaluationRunSummary
    {
        //Bir değerlendirme çalıştırmasının sonunda dönen özet.
        public string RunId { get; set; } = "";

        public string PromptVersion { get; set; } = "";

        public List<string> Models { get; set; } = new();

        public int ItemCount { get; set; }

        public int Total { get; set; }

        public int Skipped { get; set; }

        public int Succeeded { get; set; }

        public int Failed { get; set; }

        public TimeSpan Duration { get; set; }
    }
}
