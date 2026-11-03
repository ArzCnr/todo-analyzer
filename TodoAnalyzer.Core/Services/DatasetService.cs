using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace TodoAnalyzer.Core.Services
{
    public class DatasetService
    {
        private readonly string _datasetPath;

        //Veri seti klasörü ayarlardan (DatasetOptions) gelir
        public DatasetService(IOptions<DatasetOptions> datasetOptions)
        {
            _datasetPath = datasetOptions.Value.RootPath;
        }

        public DatasetStatus GetStatus()
        {
            if (!Directory.Exists(_datasetPath))
            {
                return new DatasetStatus
                {
                    IsReady = false,
                    SelectedProjectCount = 0,
                    Message = "ThesisData klasörü bulunamadı."
                };
            }

            var projectFolders = Directory.GetDirectories(
                _datasetPath,
                "Project_*");

            var projectCount = projectFolders.Length;

            return new DatasetStatus
            {
                IsReady = projectCount > 0,
                SelectedProjectCount = projectCount,
                Message = projectCount > 0
                    ? "Veri seti klasörleri bulundu."
                    : "Henüz proje bulunmuyor."
            };
        }


        public List<ProjectAnalysis> GetProjects()
        {
            var projects = new List<ProjectAnalysis>();

            if (!Directory.Exists(_datasetPath))
            {
                return projects;
            }

            var projectFolders = Directory.GetDirectories(
                _datasetPath,
                "Project_*");

            foreach (var folder in projectFolders)
            {
                var analysisPath = Path.Combine(
                    folder,
                    "analysis.json");

                if (!File.Exists(analysisPath))
                {
                    continue;
                }

                try
                {
                    var json = File.ReadAllText(analysisPath);

                    var project = JsonSerializer.Deserialize<ProjectAnalysis>(
                        json,
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });

                    if (project != null)
                    {
                        projects.Add(project);
                    }
                }
                catch (JsonException)
                {
                    // Geçersiz JSON içeren dosyayı şimdilik atla.
                }
            }

            return projects;
        }
    }
}
