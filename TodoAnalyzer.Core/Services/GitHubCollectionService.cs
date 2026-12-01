
using System.Text.Json;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Services
{
    public class GitHubCollectionService
    {
        private readonly GitHubRepositoryService _githubService;
        private readonly RepositoryAnalysisService _analysisService;
        private readonly DatasetManifestService _manifestService;

        private readonly string _datasetPath;

        private const int TargetProjectCount = 200;
        private const int MinimumTodoFixmeCount = 10;

        // GitHub araması tek sorguda en fazla 1000 sonuç verir.
        // Arama yüksekten düşüğe yıldız aralıklarına bölünür; böylece daha fazla adaya
        // ulaşılır ve "yıldız sayısına göre azalan" sıralama korunur.
        // Son aralık 5'ten başlar: en az 5 yıldız kriteri değişmez.
        private static readonly string[] StarRanges =
        {
            ">=10000", "5000..9999", "3000..4999", "2000..2999",
            "1500..1999", "1000..1499", "700..999", "500..699",
            "400..499", "300..399", "250..299", "200..249", "100..199",
            "50..99", "20..49", "5..19"
        };

        public GitHubCollectionService(
            GitHubRepositoryService githubService,
            RepositoryAnalysisService analysisService,
            DatasetManifestService datasetManifest,
            IOptions<DatasetOptions> datasetOptions)
        {
            _githubService = githubService;
            _analysisService = analysisService;
            _manifestService = datasetManifest;
            _datasetPath = datasetOptions.Value.RootPath;
        }


        public async Task<string> CollectAsync(
            CancellationToken cancellationToken = default)
        {
            Directory.CreateDirectory(_datasetPath);

            string tempRoot = Path.Combine(_datasetPath, "Temp");
            Directory.CreateDirectory(tempRoot);

            var manifest = await _manifestService.LoadAsync(cancellationToken);

            // Hedef artırıldıysa (örneğin 30'dan 200'e), eski "tamamlandı" işareti kaldırılır
            // ve toplama mevcut projelerin üzerine devam eder.
            if (manifest.IsComplete && manifest.Projects.Count < TargetProjectCount)
            {
                manifest.IsComplete = false;
            }

            manifest.TargetProjectCount = TargetProjectCount;

            if (manifest.IsComplete)
            {
                return $"Veri seti zaten tamamlanmış. " +
                       $"{manifest.SelectedProjectCount} proje mevcut.";
            }

            // Daha önce kabul edilmiş projeleri tekrar indirme.
            // Liste bir kez okunur, kabul edilen her projeyle güncellenir.
            var existingProjects = GetExistingProjectNames();
            int acceptedCount = existingProjects.Count;

            if (acceptedCount >= TargetProjectCount)
            {
                manifest.IsComplete = true;
                await _manifestService.SaveAsync(manifest, cancellationToken);

                return $"Hedef tamamlandı: {acceptedCount} uygun proje mevcut.";
            }

            // Yetersiz TODO/FIXME nedeniyle elenen projeleri tekrar klonlama.
            var permanentlyRejected = manifest.RejectedProjects
                .Where(p => p.Reason == RejectionReasons.InsufficientTodoFixme)
                .Select(p => p.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            int scannedCount = 0;
            int pagesRead = 0;

            foreach (var starsRange in StarRanges)
            {
                if (acceptedCount >= TargetProjectCount)
                {
                    break;
                }

                for (int page = 1;
                     page <= GitHubRepositoryService.MaxPageCount
                     && acceptedCount < TargetProjectCount;
                     page++)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    var candidates = await _githubService.GetRepositoriesAsync(
                        starsRange,
                        page,
                        cancellationToken);

                    pagesRead++;

                    Console.WriteLine(
                        $"GitHub [{starsRange}] sayfa {page}: alınan aday proje sayısı: {candidates.Count}");

                    foreach (var repository in candidates)
                    {
                        cancellationToken.ThrowIfCancellationRequested();

                        if (acceptedCount >= TargetProjectCount)
                        {
                            break;
                        }

                        if (existingProjects.Contains(repository.Name)
                            || permanentlyRejected.Contains(repository.Name))
                        {
                            continue;
                        }

                        Console.WriteLine(
                            $"ADAY İŞLENİYOR: {repository.Name} " +
                            $"(kabul edilen: {acceptedCount}/{TargetProjectCount})");

                        scannedCount++;

                        bool isAccepted = await ProcessCandidateAsync(
                            repository,
                            tempRoot,
                            manifest,
                            cancellationToken);

                        if (isAccepted)
                        {
                            acceptedCount++;
                            existingProjects.Add(repository.Name);

                            Console.WriteLine(
                                $"Proje kabul edildi: {repository.Name} " +
                                $"({acceptedCount}/{TargetProjectCount})");
                        }
                        else
                        {
                            permanentlyRejected.UnionWith(manifest.RejectedProjects
                                .Where(p => p.Reason == RejectionReasons.InsufficientTodoFixme)
                                .Select(p => p.Name));
                        }
                    }

                    // Bu aralığın son sayfasına ulaşıldı; sonraki yıldız aralığına geç.
                    if (candidates.Count < GitHubRepositoryService.PageSize)
                    {
                        break;
                    }
                }
            }

            manifest.IsComplete = acceptedCount >= TargetProjectCount;

            await _manifestService.SaveAsync(
                manifest,
                cancellationToken);

            return manifest.IsComplete
                ? $"Hedef tamamlandı: {acceptedCount} uygun proje mevcut."
                : $"Aday listesi tükendi ({pagesRead} sayfa, bu çalıştırmada " +
                  $"{scannedCount} aday tarandı). Uygun proje sayısı: " +
                  $"{acceptedCount}/{TargetProjectCount}.";
        }

        // Adayı klonlar, tarar ve uygunsa kalıcı klasöre taşır.
        // Uygun değilse veya hata oluşursa nedenini manifeste yazar.
        private async Task<bool> ProcessCandidateAsync(
            Repository repository,
            string tempRoot,
            DatasetManifest manifest,
            CancellationToken cancellationToken)
        {
            // Her aday için ayrı geçici klasör kullan.
            string candidateFolder = Path.Combine(
                tempRoot,
                Guid.NewGuid().ToString("N"));

            string sourceFolder = Path.Combine(
                candidateFolder,
                "Source");

            Directory.CreateDirectory(candidateFolder);

            try
            {
                Console.WriteLine(
                    $"KLONLAMA BAŞLADI: {repository.Name}");

                string? cloneError =
                    await _analysisService.CloneRepositoryAsync(
                        repository,
                        sourceFolder);

                if (cloneError != null)
                {
                    Console.WriteLine(
                        $"Klonlama başarısız: {repository.Name}");

                    Console.WriteLine(cloneError);

                    await RecordRejectionAsync(
                        manifest,
                        repository,
                        RejectionReasons.CloneFailed,
                        0,
                        cloneError,
                        cancellationToken);

                    return false;
                }

                Console.WriteLine(
                    $"KLONLAMA TAMAMLANDI: {repository.Name}");

                TodoDataset dataset =
                    _analysisService.ScanClonedRepository(
                        sourceFolder,
                        repository.Name);

                int todoCount = dataset.Items.Count(
                    item => item.Type == "TODO");

                int fixmeCount = dataset.Items.Count(
                    item => item.Type == "FIXME");

                int totalCount = todoCount + fixmeCount;

                if (totalCount < MinimumTodoFixmeCount)
                {
                    Console.WriteLine(
                        $"Proje uygun değil: {repository.Name}. " +
                        $"TODO/FIXME sayısı: {totalCount}");

                    await RecordRejectionAsync(
                        manifest,
                        repository,
                        RejectionReasons.InsufficientTodoFixme,
                        totalCount,
                        null,
                        cancellationToken);

                    return false;
                }

                // Yalnızca uygun projeler için kalıcı klasör numarası ayır.
                // Numara mevcut en büyük Project_XX klasörüne göre belirlenir;
                // bozuk/eksik bir proje klasörü sonraki adayları engellemez.
                string projectFolder = Path.Combine(
                    _datasetPath,
                    $"Project_{GetNextProjectFolderNumber():D2}");

                int csFileCount = Directory
                    .GetFiles(
                        sourceFolder,
                        "*.cs",
                        SearchOption.AllDirectories)
                    .Count(file =>
                    {
                        var relativePath = Path.GetRelativePath(
                            sourceFolder,
                            file);

                        return !relativePath.Split(
                                Path.DirectorySeparatorChar,
                                Path.AltDirectorySeparatorChar)
                            .Any(part =>
                                part is "bin" or "obj" or ".git");
                    });

                var analysis = new ProjectAnalysis
                {
                    Name = repository.Name,
                    Url = repository.Url,
                    Stars = repository.Stars,
                    SizeKb = repository.SizeKb,
                    CsFileCount = csFileCount,
                    TodoCount = todoCount,
                    FixmeCount = fixmeCount,
                    TotalTodoFixme = totalCount
                };

                var jsonOptions = new JsonSerializerOptions
                {
                    WriteIndented = true
                };

                await File.WriteAllTextAsync(
                    Path.Combine(candidateFolder, "analysis.json"),
                    JsonSerializer.Serialize(analysis, jsonOptions),
                    cancellationToken);

                await File.WriteAllTextAsync(
                    Path.Combine(candidateFolder, "todo_items.json"),
                    JsonSerializer.Serialize(dataset, jsonOptions),
                    cancellationToken);

                string? commitSha =
                    await _analysisService.GetCommitShaAsync(sourceFolder);

                var manifestProject = new ProjectManifestEntry
                {
                    Name = repository.Name,
                    Url = repository.Url,
                    CommitSha = commitSha ?? "",
                    TodoCount = todoCount,
                    FixmeCount = fixmeCount,
                    TotalTodoFixme = totalCount
                };

                // Geçici klasörü kalıcı proje klasörüne taşı.
                Directory.Move(candidateFolder, projectFolder);

                manifest.Projects.RemoveAll(p =>
                    string.Equals(
                        p.Name,
                        repository.Name,
                        StringComparison.OrdinalIgnoreCase));

                manifest.RejectedProjects.RemoveAll(p =>
                    string.Equals(
                        p.Name,
                        repository.Name,
                        StringComparison.OrdinalIgnoreCase));

                manifest.Projects.Add(manifestProject);

                await _manifestService.SaveAsync(
                    manifest,
                    cancellationToken);

                return true;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                Console.WriteLine(
                    $"Proje işlenemedi: {repository.Name}");

                Console.WriteLine(ex.Message);

                await RecordRejectionAsync(
                    manifest,
                    repository,
                    RejectionReasons.ProcessingFailed,
                    0,
                    ex.Message,
                    cancellationToken);

                return false;
            }
            finally
            {
                // Directory.Move başarılıysa geçici klasör artık yoktur;
                // kabul edilen proje silinmez. Temizlenemezse toplama durmaz.
                if (Directory.Exists(candidateFolder))
                {
                    DirectoryCleaner.TryDeleteDirectory(candidateFolder);
                }
            }
        }

        private async Task RecordRejectionAsync(
            DatasetManifest manifest,
            Repository repository,
            string reason,
            int totalTodoFixme,
            string? error,
            CancellationToken cancellationToken)
        {
            manifest.RejectedProjects.RemoveAll(p =>
                string.Equals(
                    p.Name,
                    repository.Name,
                    StringComparison.OrdinalIgnoreCase));

            manifest.RejectedProjects.Add(new RejectedProjectEntry
            {
                Name = repository.Name,
                Url = repository.Url,
                Reason = reason,
                TotalTodoFixme = totalTodoFixme,
                Error = error,
                CheckedAtUtc = DateTime.UtcNow
            });

            await _manifestService.SaveAsync(
                manifest,
                cancellationToken);
        }

        private HashSet<string> GetExistingProjectNames()
        {
            var names = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);

            if (!Directory.Exists(_datasetPath))
                return names;

            foreach (var folder in Directory.GetDirectories(
                         _datasetPath, "Project_*"))
            {
                var analysisPath = Path.Combine(
                    folder, "analysis.json");

                var todoItemsPath = Path.Combine(
                    folder, "todo_items.json");

                // Her iki dosyanın da bulunması gerekiyor.
                if (!File.Exists(analysisPath) ||
                    !File.Exists(todoItemsPath))
                {
                    continue;
                }

                try
                {
                    var analysisJson = File.ReadAllText(analysisPath);

                    var analysis = JsonSerializer.Deserialize<ProjectAnalysis>(
                        analysisJson,
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });

                    if (analysis == null)
                        continue;

                    if (analysis.TotalTodoFixme < MinimumTodoFixmeCount)
                        continue;

                    var todoItemsJson = File.ReadAllText(todoItemsPath);

                    var dataset = JsonSerializer.Deserialize<TodoDataset>(
                        todoItemsJson,
                        new JsonSerializerOptions
                        {
                            PropertyNameCaseInsensitive = true
                        });

                    if (dataset == null)
                        continue;

                    if (dataset.Items.Count < MinimumTodoFixmeCount)
                        continue;

                    names.Add(analysis.Name);
                }
                catch (JsonException)
                {
                    // Geçersiz JSON içeren projeyi mevcut kabul etme.
                }
                catch (IOException)
                {
                    // Okunamayan dosyayı mevcut kabul etme.
                }
                catch (UnauthorizedAccessException)
                {
                    // Erişilemeyen dosyayı mevcut kabul etme.
                }
            }

            return names;
        }
        private int GetNextProjectFolderNumber()
        {
            if (!Directory.Exists(_datasetPath))
            {
                return 1;
            }

            int maxNumber = 0;

            foreach (var folder in Directory.GetDirectories(
                _datasetPath, "Project_*"))
            {
                string folderName = Path.GetFileName(folder);

                string numberPart = folderName.Replace("Project_", "");

                if (int.TryParse(numberPart, out int number))
                {
                    if (number > maxNumber)
                    {
                        maxNumber = number;
                    }
                }
            }

            return maxNumber + 1;
        }
    }



}
