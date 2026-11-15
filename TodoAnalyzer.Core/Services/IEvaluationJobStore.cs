
using TodoAnalyzer.Core.Models;

namespace TodoAnalyzer.Core.Services
{
    // Toplu LLM değerlendirme işlerinin (EvaluationJob) kalıcı olarak saklandığı depo.
    public interface IEvaluationJobStore
    {
        // Yeni iş kaydı ekler. Api, mesajı kuyruğa göndermeden önce çağırır.
        Task CreateAsync(
            EvaluationJob job,
            CancellationToken cancellationToken = default);

        // Kimliğe göre işi getirir; bulunamazsa null döner.
        Task<EvaluationJob?> GetAsync(
            string id,
            CancellationToken cancellationToken = default);

        // Durumu, ilerlemeyi ve sonuç alanlarını günceller.
        Task UpdateAsync(
            EvaluationJob job,
            CancellationToken cancellationToken = default);

        // Queued veya Running durumundaki işi getirir; yoksa null döner.
        Task<EvaluationJob?> GetActiveJobAsync(
            CancellationToken cancellationToken = default);

        // En yeni işleri oluşturulma zamanına göre azalan sırada getirir.
        Task<List<EvaluationJob>> ListRecentAsync(
            int count,
            CancellationToken cancellationToken = default);
    }
}
