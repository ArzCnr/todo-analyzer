
namespace TodoAnalyzer.Core.Models
{
    // Değerlendirme sürerken belirli aralıklarla alınan tek bir kaynak ölçümü.
    // Bir ölçüm okunamazsa ilgili alan boş (null) kalır; değer uydurulmaz.
    public class ResourceSample
    {
        public long Id { get; set; }

        // Hangi değerlendirme işi sırasında ölçüldü?
        public string JobId { get; set; } = "";

        public DateTime SampledAtUtc { get; set; } = DateTime.UtcNow;

        // İş kaydına göre o an çalışan model.
        public string? CurrentModel { get; set; }

        // Ollama'ya göre o an bellekte yüklü modeller (ör. "qwen2.5-coder:7b").
        public string? LoadedModels { get; set; }

        // nvidia-smi: ekran kartının TAMAMI (Windows ekranı, tarayıcı vb. dahil).
        public int? GpuMemoryUsedMb { get; set; }

        public int? GpuMemoryTotalMb { get; set; }

        public int? GpuUtilizationPercent { get; set; }

        // Ollama /api/ps: yüklü modellerin kendi VRAM payı.
        public int? ModelVramMb { get; set; }

        // Ollama süreçlerinin (ollama + llama-server) kullandığı sistem belleği.
        public int? OllamaRamMb { get; set; }
    }
}
