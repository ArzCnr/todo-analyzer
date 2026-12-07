using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Llm;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Services
{
    // Sunum (demo) için: tek bir GitHub projesini indirir, TODO/FIXME yorumlarını tarar,
    // ilk birkaç yorumu iki modelle değerlendirir ve sonucu döndürür.
    //
    // TEZ VERİSİNE DOKUNMAZ:
    //  - Veritabanı (llm_evaluations.db) kullanılmaz; sonuç yalnızca cevap olarak döner.
    //  - ThesisData klasörü kullanılmaz; proje Windows'un geçici klasörüne indirilir ve sonunda silinir.
    //  - İstem (TodoEvaluationPrompt) değiştirilmez; tezdeki istem aynen kullanılır.
    public class DemoAnalysisService
    {
        public const int MaxItemsLimit = 20;

        // Yalnızca https://github.com/sahip/proje biçimi kabul edilir.
        // Bu kontrol, git komutuna beklenmeyen bir metin gönderilmesini de engeller.
        private static readonly Regex GitHubUrlRegex = new(
            @"^https://github\.com/(?<owner>[A-Za-z0-9-]+)/(?<repo>[A-Za-z0-9._-]+?)(\.git)?/?$",
            RegexOptions.Compiled);

        private readonly RepositoryAnalysisService _repositoryService;
        private readonly OllamaClient _ollama;
        private readonly OllamaOptions _ollamaOptions;

        public DemoAnalysisService(
            RepositoryAnalysisService repositoryService,
            OllamaClient ollama,
            IOptions<OllamaOptions> ollamaOptions)
        {
            _repositoryService = repositoryService;
            _ollama = ollama;
            _ollamaOptions = ollamaOptions.Value;
        }

        public async Task<DemoAnalysisResult> AnalyzeAsync(
            DemoAnalysisRequest request,
            CancellationToken cancellationToken = default)
        {
            // 1) Bağlantıyı kontrol et
            var match = GitHubUrlRegex.Match((request.RepositoryUrl ?? "").Trim());

            if (!match.Success)
            {
                throw new ArgumentException(
                    "Geçersiz bağlantı. Örnek: https://github.com/ardalis/CleanArchitecture");
            }

            string owner = match.Groups["owner"].Value;
            string repo = match.Groups["repo"].Value;

            // Tezde modele gönderilen proje adı da "sahip/proje" biçimindeydi.
            string projectName = $"{owner}/{repo}";
            string cloneUrl = $"https://github.com/{owner}/{repo}";
            int maxItems = Math.Clamp(request.MaxItems, 1, MaxItemsLimit);

            // 2) Modeller yüklü mü? (Boşuna indirme yapmamak için en başta kontrol edilir.)
            if (_ollamaOptions.Models.Count == 0)
            {
                throw new InvalidOperationException(
                    "Ollama:Models ayarında model tanımlı değil.");
            }

            foreach (var model in _ollamaOptions.Models)
            {
                if (await _ollama.GetModelInfoAsync(model, cancellationToken) == null)
                {
                    throw new InvalidOperationException(
                        $"Model Ollama'da yüklü değil: {model}");
                }
            }

            var stopwatch = Stopwatch.StartNew();

            // 3) Geçici klasör: tez verisinin (ThesisData) DIŞINDA
            string workFolder = Path.Combine(
                Path.GetTempPath(),
                "TodoAnalyzerDemo",
                Guid.NewGuid().ToString("N"));

            try
            {
                // 4) Projeyi indir (tezdeki indirme metodu)
                var cloneError = await _repositoryService.CloneRepositoryAsync(
                    new Repository { Name = projectName, Url = cloneUrl },
                    workFolder);

                if (cloneError != null)
                {
                    throw new InvalidOperationException(
                        "Proje indirilemedi. Proje gizli olabilir, adres yanlış olabilir " +
                        $"veya indirme çok uzun sürmüş olabilir. Ayrıntı: {cloneError}");
                }

                string? commitSha = await _repositoryService.GetCommitShaAsync(workFolder);

                // 5) TODO/FIXME yorumlarını tara (tezdeki tarayıcı)
                var dataset = _repositoryService.ScanClonedRepository(workFolder, projectName);

                if (dataset.Items.Count == 0)
                {
                    throw new InvalidOperationException(
                        "Projede TODO veya FIXME yorumu bulunamadı " +
                        "(ya da proje C# dosyası içermiyor).");
                }

                var items = dataset.Items.Take(maxItems).ToList();

                var itemResults = items.Select(item => new DemoItemResult
                {
                    Type = item.Type,
                    File = item.File,
                    Line = item.Line,
                    Comment = item.Text
                }).ToList();

                // 6) Tezdeki gibi model model değerlendir:
                //    önce bütün yorumlar birinci modelle, sonra ikinci modelle.
                foreach (var model in _ollamaOptions.Models)
                {
                    for (int i = 0; i < items.Count; i++)
                    {
                        var r = await _ollama.EvaluateAsync(
                            model, projectName, items[i], cancellationToken);

                        itemResults[i].Decisions.Add(new DemoModelDecision
                        {
                            Model = model,
                            Success = r.Success,
                            Category = r.Category,
                            Priority = r.Priority,
                            Rationale = r.Rationale,
                            DurationMs = Math.Round(r.WallDurationMs),
                            Error = r.Error
                        });
                    }
                }

                // 7) İki model aynı kararı vermiş mi?
                foreach (var itemResult in itemResults)
                {
                    var ok = itemResult.Decisions.Where(d => d.Success).ToList();

                    if (ok.Count == _ollamaOptions.Models.Count && ok.Count > 1)
                    {
                        itemResult.SameCategory = ok.All(d => d.Category == ok[0].Category);
                        itemResult.SamePriority = ok.All(d => d.Priority == ok[0].Priority);
                    }
                }

                return new DemoAnalysisResult
                {
                    Project = projectName,
                    RepositoryUrl = cloneUrl,
                    CommitSha = commitSha,
                    TotalTodoFixme = dataset.Items.Count,
                    EvaluatedCount = items.Count,
                    PromptVersion = TodoEvaluationPrompt.Version,
                    SameCategoryCount = itemResults.Count(x => x.SameCategory),
                    SamePriorityCount = itemResults.Count(x => x.SamePriority),
                    TotalDurationSeconds = Math.Round(stopwatch.Elapsed.TotalSeconds, 1),
                    Items = itemResults
                };
            }
            finally
            {
                // 8) Geçici klasörü her durumda sil (hata olsa bile)
                DirectoryCleaner.TryDeleteDirectory(workFolder);
            }
        }
    }
}