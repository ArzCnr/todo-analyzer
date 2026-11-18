using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Services;

namespace TodoAnalyzer.Worker;

// "Gözlemci": değerlendirme sürerken 2 saniyede bir kaynak kullanımını ölçüp kaydeder.
// Değerlendirmeye karışmaz; çalışan bir iş yoksa hiçbir şey yapmaz.
public class ResourceSampler : BackgroundService
{
    private static readonly TimeSpan SampleInterval = TimeSpan.FromSeconds(2);

    private readonly ResourceReader _reader;
    private readonly IEvaluationJobStore _jobStore;
    private readonly IResourceSampleStore _sampleStore;
    private readonly ILogger<ResourceSampler> _logger;

    public ResourceSampler(
        ResourceReader reader,
        IEvaluationJobStore jobStore,
        IResourceSampleStore sampleStore,
        ILogger<ResourceSampler> logger)
    {
        _reader = reader;
        _jobStore = jobStore;
        _sampleStore = sampleStore;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Worker kapanana kadar dön.
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                // 1) 2 saniye bekle.
                await Task.Delay(SampleInterval, stoppingToken);

                // 2) Çalışan bir değerlendirme işi var mı?
                var job = await _jobStore.GetActiveJobAsync(stoppingToken);

                if (job == null || job.Status != CollectionJobStatus.Running)
                {
                    continue;   // yoksa ölçme, başa dön
                }

                // 3) Üç ölçümü al.
                var gpu = _reader.ReadGpu();
                var ollama = await _reader.ReadOllamaModelsAsync(stoppingToken);
                int? ramMb = _reader.ReadOllamaRamMb();

                // 4) Tek satırda topla ve kaydet.
                var sample = new ResourceSample
                {
                    JobId = job.Id,
                    SampledAtUtc = DateTime.UtcNow,
                    CurrentModel = job.CurrentModel,
                    LoadedModels = ollama.LoadedModels,
                    GpuMemoryUsedMb = gpu.UsedMb,
                    GpuMemoryTotalMb = gpu.TotalMb,
                    GpuUtilizationPercent = gpu.UtilizationPercent,
                    ModelVramMb = ollama.VramMb,
                    OllamaRamMb = ramMb
                };

                await _sampleStore.SaveAsync(sample, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;   // Worker kapatılıyor
            }
            catch (Exception ex)
            {
                // Tek bir ölçüm hatası gözlemciyi durdurmasın; bir sonrakini dene.
                _logger.LogWarning("Kaynak ölçümü kaydedilemedi: {Message}", ex.Message);
            }
        }
    }
}
