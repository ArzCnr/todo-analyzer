using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Services;

namespace TodoAnalyzer.Worker;

// Değerlendirme servisinden gelen "şu kadar bitti" haberlerini dinler
// ve her 10 kayıtta bir iş kaydına (EvaluationJobs tablosu) yazar.
public class EvaluationJobProgress : IProgress<EvaluationProgress>
{
    // Kaç kayıtta bir veritabanına yazılacağı.
    private const int SaveEvery = 10;

    private readonly EvaluationJob _job;
    private readonly IEvaluationJobStore _jobStore;

    // En son hangi noktada kaydettik?
    private int _lastSavedProcessed = 0;

    public EvaluationJobProgress(EvaluationJob job, IEvaluationJobStore jobStore)
    {
        _job = job;
        _jobStore = jobStore;
    }

    // Servis her kayıttan sonra bu metodu çağırır.
    public void Report(EvaluationProgress value)
    {
        // 1) Gelen bilgileri iş nesnesine kopyala (yalnızca bellekte).
        _job.CurrentModel = value.CurrentModel;
        _job.Total = value.Total;
        _job.Processed = value.Processed;
        _job.Skipped = value.Skipped;
        _job.Succeeded = value.Succeeded;
        _job.Failed = value.Failed;

        // 2) Kaydetme zamanı geldi mi? (10 kayıt geçtiyse veya iş bittiyse)
        bool tenMoreDone = value.Processed - _lastSavedProcessed >= SaveEvery;
        bool allDone = value.Processed == value.Total;

        if (!tenMoreDone && !allDone)
        {
            return;
        }

        // 3) Veritabanına yaz. Report metodu senkron olduğu için
        //    yazma işleminin bitmesini burada bekliyoruz.
        _jobStore.UpdateAsync(_job).GetAwaiter().GetResult();

        _lastSavedProcessed = value.Processed;
    }
}
