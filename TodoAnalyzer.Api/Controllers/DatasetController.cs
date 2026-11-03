using Microsoft.AspNetCore.Mvc;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Services;

namespace TodoAnalyzer.Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class DatasetController : ControllerBase
    {
        private readonly DatasetService _datasetService;
        private readonly TodoScannerService _todoScannerService;
        private readonly IWebHostEnvironment _environment;
        public DatasetController(DatasetService datasetService, TodoScannerService todoScannerService, IWebHostEnvironment environment)
        {
            _datasetService = datasetService;
            _todoScannerService = todoScannerService;
            _environment = environment;
        }

        [HttpGet("status")]
        public ActionResult<DatasetStatus> GetStatus()
        {
            var status = _datasetService.GetStatus();

            return Ok(status);
        }

        [HttpGet("projects")]
        public ActionResult<List<ProjectAnalysis>> GetProjects()
        {
            var projects = _datasetService.GetProjects();

            return Ok(projects);
        }


        [HttpPost("test-scan")]
        public ActionResult<TodoDataset> TestScan()
        {
            var sourcePath = Path.Combine(
                _environment.ContentRootPath,
                "TestSource");

            var dataset = _todoScannerService.ScanProject(
                sourcePath,
                "TestProject");

            var outputFolder = Path.Combine(
                _environment.ContentRootPath,
                "ThesisData",
                "TestProject");

            Directory.CreateDirectory(outputFolder);

            var outputPath = Path.Combine(
                outputFolder,
                "todo_items.json");

            var json = System.Text.Json.JsonSerializer.Serialize(
                dataset,
                new System.Text.Json.JsonSerializerOptions
                {
                    WriteIndented = true
                });

            System.IO.File.WriteAllText(outputPath, json);

            return Ok(dataset);
        }

    }
}
