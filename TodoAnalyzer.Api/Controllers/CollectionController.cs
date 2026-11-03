using Microsoft.AspNetCore.Mvc;
using TodoAnalyzer.Core.Messaging;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Services;

namespace TodoAnalyzer.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class CollectionController : ControllerBase
    {
        private const int MaxJobListCount = 100;

        private readonly ICollectionJobStore _jobStore;
        private readonly ICollectionJobPublisher _publisher;

        public CollectionController(
            ICollectionJobStore jobStore,
            ICollectionJobPublisher publisher)
        {
            _jobStore = jobStore;
            _publisher = publisher;
        }

        // Toplama işini kuyruğa bırakır ve beklemeden 202 döner.
        // İşi Worker çalıştırır; durum GET jobs/{id} ile izlenir.
        [HttpPost("start")]
        public async Task<IActionResult> StartCollection(CancellationToken cancellationToken)
        {
            // 1) Aynı veri kümesi üzerinde iki toplama işi çalışmasın.
            var activeJob = await _jobStore.GetActiveJobAsync(cancellationToken);

            if (activeJob != null)
            {
                return Conflict(new
                {
                    message = "Zaten devam eden bir toplama işi var.",
                    jobId = activeJob.Id,
                    status = activeJob.Status
                });
            }

            // 2) Kaydı mesajdan önce oluştur; Worker mesajı aldığında kaydı bulabilsin.
            var job = new CollectionJob();
            await _jobStore.CreateAsync(job, cancellationToken);

            // 3) Kayıt oluştuktan sonra istemci bağlantıyı kesse bile yarıda bırakma;
            //    aksi halde kayıt sonsuza kadar Queued kalır.
            try
            {
                await _publisher.PublishAsync(
                    new CollectionJobMessage { JobId = job.Id },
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

            // 4) 202 Accepted + Location: /api/Collection/jobs/{id}
            return AcceptedAtAction(
                nameof(GetJob),
                new { id = job.Id },
                new
                {
                    message = "Toplama işi kuyruğa alındı.",
                    jobId = job.Id,
                    status = job.Status
                });
        }

        [HttpGet("jobs/{id}")]
        public async Task<ActionResult<CollectionJob>> GetJob(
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

        [HttpGet("jobs")]
        public async Task<ActionResult<List<CollectionJob>>> ListJobs(
            [FromQuery] int count = 20,
            CancellationToken cancellationToken = default)
        {
            count = Math.Clamp(count, 1, MaxJobListCount);

            var jobs = await _jobStore.ListRecentAsync(count, cancellationToken);

            return Ok(jobs);
        }
    }
}
