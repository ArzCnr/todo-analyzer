using Microsoft.AspNetCore.Mvc;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Services;

namespace TodoAnalyzer.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class EvaluationController : ControllerBase
    {
        private const int MaxTrialItems = 10;

        private readonly TodoEvaluationService _evaluationService;

        public EvaluationController(TodoEvaluationService evaluationService)
        {
            _evaluationService = evaluationService;
        }

        // GEÇİCİ deneme endpoint'i: her modelle birkaç kaydı HTTP isteği içinde değerlendirir.
        // Toplu değerlendirme (715 kayıt) Worker üzerinden yapılacak; bu yalnızca kısa denemeler için.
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
