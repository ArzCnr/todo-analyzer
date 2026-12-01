
using Microsoft.AspNetCore.Mvc;
using TodoAnalyzer.Core.Services;

namespace TodoAnalyzer.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class RepositoriesController : ControllerBase
{
    private readonly GitHubRepositoryService _repositoryService;
    private readonly RepositoryAnalysisService _analysisService;


    public RepositoriesController(
        GitHubRepositoryService repositoryService,
        RepositoryAnalysisService analysisService
)
    {
        _repositoryService = repositoryService;
        _analysisService = analysisService;
    }

    // Örnek: GET api/repositories?starsRange=5000..9999&page=1
    // Varsayılan ">=5", toplamadaki en geniş yıldız koşuluyla aynıdır.
    [HttpGet]
    public async Task<IActionResult> GetRepositories(
        [FromQuery] string starsRange = ">=5",
        [FromQuery] int page = 1)
    {
        var repositories =
            await _repositoryService.GetRepositoriesAsync(starsRange, page);

        return Ok(repositories);
    }


    [HttpPost("test-clone")]
    public async Task<IActionResult> TestClone()
    {
        var repositories =
            await _repositoryService.GetRepositoriesAsync(">=5");

        if (repositories.Count == 0)
        {
            return NotFound("GitHub'dan aday proje bulunamadı.");
        }

        var repository = repositories[0];

        var destinationPath = Path.Combine(
            Directory.GetCurrentDirectory(),
            "ThesisData",
            "CloneTest",
            "Source");

        var error = await _analysisService.CloneRepositoryAsync(
            repository,
            destinationPath);

        if (error != null)
        {
            return BadRequest(new
            {
                Message = error,
                Repository = repository.Name
            });
        }

        return Ok(new
        {
            Message = "Proje başarıyla indirildi.",
            Repository = repository.Name,
            Path = destinationPath
        });
    }

}
