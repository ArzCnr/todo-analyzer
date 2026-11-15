
using TodoAnalyzer.Core.Models;

namespace TodoAnalyzer.Core.Services
{
    // LLM değerlendirme sonuçlarının kalıcı olarak saklandığı depo.
    public interface ILlmEvaluationStore
    {
        // Bir model ve prompt sürümü için BAŞARILI sonucu olan kayıtların anahtarları ("Project_07#12").
        // Kaldığı yerden devam ederken bu kayıtlar atlanır; başarısız olanlar yeniden denenir.
        Task<HashSet<string>> GetCompletedKeysAsync(
            string model,
            string promptVersion,
            CancellationToken cancellationToken = default);

        // Sonucu kaydeder. Aynı (ProjectFolder, ItemId, Model, PromptVersion) varsa günceller (upsert).
        Task SaveAsync(
            LlmEvaluation evaluation,
            CancellationToken cancellationToken = default);

        // Analiz ve CSV dışa aktarma için bir prompt sürümünün bütün sonuçları.
        Task<List<LlmEvaluation>> ListAsync(
            string promptVersion,
            CancellationToken cancellationToken = default);
    }
}
