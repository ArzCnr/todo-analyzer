using Microsoft.AspNetCore.Mvc;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Services;

namespace TodoAnalyzer.Api.Controllers
{
    // SUNUM (DEMO) için uç nokta.
    // Tek bir GitHub projesini canlı olarak analiz eder ve sonucu JSON olarak döner.
    // Tez verisine (ThesisData) ve sonuç veritabanına (llm_evaluations.db) YAZMAZ.
    [ApiController]
    [Route("api/[controller]")]
    public class DemoController : ControllerBase
    {
        private readonly DemoAnalysisService _demoService;

        public DemoController(DemoAnalysisService demoService)
        {
            _demoService = demoService;
        }

        // Örnek istek:
        // { "repositoryUrl": "https://github.com/ardalis/CleanArchitecture", "maxItems": 5 }
        [HttpPost("analyze")]
        public async Task<ActionResult<DemoAnalysisResult>> Analyze(
            [FromBody] DemoAnalysisRequest request,
            CancellationToken cancellationToken)
        {
            try
            {
                var result = await _demoService.AnalyzeAsync(request, cancellationToken);
                return Ok(result);
            }
            catch (ArgumentException ex)
            {
                // Hatalı bağlantı
                return BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                // Model yüklü değil, proje indirilemedi, TODO/FIXME yok vb.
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