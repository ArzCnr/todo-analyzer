using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Llm;
using TodoAnalyzer.Core.Messaging;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;
using TodoAnalyzer.Core.Services;

namespace TodoAnalyzer.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class EvaluationController : ControllerBase
    {
        private const int MaxTrialItems = 10;
        private const int MaxJobListCount = 100;

        private readonly TodoEvaluationService _evaluationService;
        private readonly IEvaluationJobStore _jobStore;
        private readonly IEvaluationJobPublisher _publisher;
        private readonly OllamaOptions _ollamaOptions;

        public EvaluationController(
            TodoEvaluationService evaluationService,
            IEvaluationJobStore jobStore,
            IEvaluationJobPublisher publisher,
            IOptions<OllamaOptions> ollamaOptions)
        {
            _evaluationService = evaluationService;
            _jobStore = jobStore;
            _publisher = publisher;
            _ollamaOptions = ollamaOptions.Value;
        }

        // Toplu değerlendirmeyi kuyruğa bırakır ve beklemeden 202 döner.
        // İşi Worker çalıştırır; durum GET jobs/{id} ile izlenir.
        [HttpPost("start")]
        public async Task<IActionResult> StartEvaluation(CancellationToken cancellationToken)
        {
            // 1) Aynı anda iki değerlendirme işi çalışmasın.
            var activeJob = await _jobStore.GetActiveJobAsync(cancellationToken);

            if (activeJob != null)
            {
                return Conflict(new
                {
                    message = "Zaten devam eden bir değerlendirme işi var.",
                    jobId = activeJob.Id,
                    status = activeJob.Status
                });
            }

            // 2) Kaydı mesajdan önce oluştur; Worker mesajı aldığında kaydı bulabilsin.
            //    Hangi prompt ve modellerle çalışıldığı da kayda geçer (tekrar üretilebilirlik).
            var job = new EvaluationJob
            {
                PromptVersion = TodoEvaluationPrompt.Version,
                Models = string.Join(",", _ollamaOptions.Models)
            };

            await _jobStore.CreateAsync(job, cancellationToken);

            // 3) Kayıt oluştuktan sonra istemci bağlantıyı kesse bile yarıda bırakma;
            //    aksi halde kayıt sonsuza kadar Queued kalır.
            try
            {
                await _publisher.PublishAsync(
                    new EvaluationJobMessage { JobId = job.Id },
                    CancellationToken.None);
            }
            catch (Exception ex)
            {
                job.Status = CollectionJobStatus.Failed;
                job.CompletedAtUtc = DateTime.UtcNow;
                job.Error = $"Kuyruğa gönderilemedi: {ex.Message}";

                await _jobStore.UpdateAsync(job, CancellationToken.None);

                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    message = "RabbitMQ'ya ulaşılamadı. İş başlatılamadı.",
                    jobId = job.Id,
                    error = ex.Message
                });
            }

            // 4) 202 Accepted + Location: /api/Evaluation/jobs/{id}
            return AcceptedAtAction(
                nameof(GetJob),
                new { id = job.Id },
                new
                {
                    message = "Değerlendirme işi kuyruğa alındı.",
                    jobId = job.Id,
                    status = job.Status
                });
        }

        // Bir işin durumu ve ilerlemesi (Processed / Total).
        [HttpGet("jobs/{id}")]
        public async Task<ActionResult<EvaluationJob>> GetJob(
            string id,
            CancellationToken cancellationToken)
        {
            var job = await _jobStore.GetAsync(id, cancellationToken);

            if (job == null)
            {
                return NotFound(new { message = $"İş bulunamadı: {id}" });
            }

            return Ok(job);
        }

        // Son işler, en yeni önce.
        [HttpGet("jobs")]
        public async Task<ActionResult<List<EvaluationJob>>> ListJobs(
            [FromQuery] int count = 20,
            CancellationToken cancellationToken = default)
        {
            count = Math.Clamp(count, 1, MaxJobListCount);

            var jobs = await _jobStore.ListRecentAsync(count, cancellationToken);

            return Ok(jobs);
        }

        // GEÇİCİ deneme endpoint'i: her modelle birkaç kaydı HTTP isteği içinde değerlendirir.
        // Toplu değerlendirme start endpoint'i ve Worker üzerinden yapılır; bu yalnızca kısa denemeler için.
        [HttpPost("trial")]
        public async Task<ActionResult<EvaluationRunSummary>> Trial(
            [FromQuery] int maxItems = 3,
            CancellationToken cancellationToken = default)
        {
            maxItems = Math.Clamp(maxItems, 1, MaxTrialItems);

            try
            {
                var summary = await _evaluationService.RunAsync(
                    runId: $"trial-{DateTime.UtcNow:yyyyMMddHHmmss}",
                    maxItemsPerModel: maxItems,
                    cancellationToken: cancellationToken);

                return Ok(summary);
            }
            catch (InvalidOperationException ex)
            {
                // Ör. model Ollama'da yüklü değil.
                return BadRequest(new { message = ex.Message });
            }
            catch (HttpRequestException ex)
            {
                return StatusCode(StatusCodes.Status503ServiceUnavailable, new
                {
                    message = "Ollama'ya ulaşılamadı. Ollama açık mı?",
                    error = ex.Message
                });
            }
        }
    }
}
