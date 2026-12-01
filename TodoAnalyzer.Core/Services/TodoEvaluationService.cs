
using System.Diagnostics;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Llm;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Services
{
    // Veri setindeki TODO/FIXME kayıtlarını ayarlardaki her modelle değerlendirir.
    // Modeller sırayla çalışır (önce bütün kayıtlar birinci modelle, sonra ikinciyle);
    // böylece GPU belleğinde model değişimi yalnızca bir kez olur.
    public class TodoEvaluationService
    {
        private readonly OllamaClient _ollama;
        private readonly ILlmEvaluationStore _store;
        private readonly OllamaOptions _ollamaOptions;
        private readonly string _datasetPath;

        public TodoEvaluationService(
            OllamaClient ollama,
            ILlmEvaluationStore store,
            IOptions<OllamaOptions> ollamaOptions,
            IOptions<DatasetOptions> datasetOptions)
        {
            _ollama = ollama;
            _store = store;
            _ollamaOptions = ollamaOptions.Value;
            _datasetPath = datasetOptions.Value.RootPath;
        }

        // maxItemsPerModel: null ise bütün kayıtlar; deneme için küçük bir sayı verilebilir.
        // Daha önce başarıyla değerlendirilmiş kayıtlar atlanır (kaldığı yerden devam).
        public async Task<EvaluationRunSummary> RunAsync(
            string runId,
            int? maxItemsPerModel = null,
            IProgress<EvaluationProgress>? progress = null,
            CancellationToken cancellationToken = default)
        {
            if (_ollamaOptions.Models.Count == 0)
            {
                throw new InvalidOperationException(
                    "Ollama:Models ayarında model tanımlı değil.");
            }

            var items = LoadItems();

            if (maxItemsPerModel.HasValue)
            {
                items = items.Take(maxItemsPerModel.Value).ToList();
            }

            var stopwatch = Stopwatch.StartNew();

            var state = new EvaluationProgress
            {
                Total = items.Count * _ollamaOptions.Models.Count
            };

            foreach (var model in _ollamaOptions.Models)
            {
                // Model yüklü değilse en başta dur; aksi halde her kayıt tek tek başarısız olurdu.
                var modelInfo = await _ollama.GetModelInfoAsync(model, cancellationToken)
                    ?? throw new InvalidOperationException(
                        $"Model Ollama'da yüklü değil: {model}");

                var completedKeys = await _store.GetCompletedKeysAsync(
                    model,
                    TodoEvaluationPrompt.Version,
                    cancellationToken);

                state.CurrentModel = model;

                Console.WriteLine(
                    $"DEĞERLENDİRME: {model} ({modelInfo.ParameterSize}, {modelInfo.QuantizationLevel}) - " +
                    $"{items.Count} kayıt, {completedKeys.Count} kayıt daha önce tamamlanmış.");

                foreach (var entry in items)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    string key = LlmEvaluation.CreateKey(entry.ProjectFolder, entry.Item.Id);

                    if (completedKeys.Contains(key))
                    {
                        state.Skipped++;
                        state.Processed++;
                        progress?.Report(Snapshot(state));
                        continue;
                    }

                    var result = await _ollama.EvaluateAsync(
                        model,
                        entry.ProjectName,
                        entry.Item,
                        cancellationToken);

                    await _store.SaveAsync(
                        ToEvaluation(runId, entry, modelInfo, result),
                        cancellationToken);

                    if (result.Success)
                    {
                        state.Succeeded++;
                    }
                    else
                    {
                        state.Failed++;
                        Console.WriteLine($"Başarısız: {model} {key} - {result.Error}");
                    }

                    state.Processed++;
                    progress?.Report(Snapshot(state));
                }
            }

            return new EvaluationRunSummary
            {
                RunId = runId,
                PromptVersion = TodoEvaluationPrompt.Version,
                Models = _ollamaOptions.Models.ToList(),
                ItemCount = items.Count,
                Total = state.Total,
                Skipped = state.Skipped,
                Succeeded = state.Succeeded,
                Failed = state.Failed,
                Duration = stopwatch.Elapsed
            };
        }

        // Project_01..Project_30 klasörlerindeki todo_items.json dosyalarını klasör ve Id sırasıyla okur.
        private List<DatasetEntry> LoadItems()
        {
            var jsonOptions = new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            };

            var entries = new List<DatasetEntry>();

            var projectFolders = Directory
                .GetDirectories(_datasetPath, "Project_*")
                .OrderBy(folder => Path.GetFileName(folder), StringComparer.Ordinal);

            foreach (var folder in projectFolders)
            {
                var todoItemsPath = Path.Combine(folder, "todo_items.json");

                if (!File.Exists(todoItemsPath))
                {
                    continue;
                }

                var dataset = JsonSerializer.Deserialize<TodoDataset>(
                    File.ReadAllText(todoItemsPath),
                    jsonOptions);

                if (dataset == null)
                {
                    continue;
                }

                string projectFolder = Path.GetFileName(folder);

                foreach (var item in dataset.Items.OrderBy(i => i.Id))
                {
                    entries.Add(new DatasetEntry(projectFolder, dataset.Project, item));
                }
            }

            return entries;
        }

        private static LlmEvaluation ToEvaluation(
            string runId,
            DatasetEntry entry,
            OllamaModelInfo modelInfo,
            OllamaEvaluationResult result)
        {
            return new LlmEvaluation
            {
                RunId = runId,
                ProjectFolder = entry.ProjectFolder,
                ProjectName = entry.ProjectName,
                ItemId = entry.Item.Id,
                ItemType = entry.Item.Type,
                FilePath = entry.Item.File,
                Line = entry.Item.Line,
                CommentText = entry.Item.Text ?? "",
                CodeContext = entry.Item.Context ?? "",
                Model = result.Model,
                ModelDigest = modelInfo.Digest,
                PromptVersion = TodoEvaluationPrompt.Version,
                Success = result.Success,
                Error = result.Error,
                Category = result.Category,
                Priority = result.Priority,
                Rationale = result.Rationale,
                RawResponse = result.RawResponse,
                RequestJson = result.RequestJson,
                TotalDurationMs = result.TotalDurationMs,
                LoadDurationMs = result.LoadDurationMs,
                PromptEvalDurationMs = result.PromptEvalDurationMs,
                EvalDurationMs = result.EvalDurationMs,
                PromptTokens = result.PromptTokens,
                OutputTokens = result.OutputTokens,
                WallDurationMs = result.WallDurationMs,
                CreatedAtUtc = DateTime.UtcNow
            };
        }

        // Dinleyen taraf nesneyi saklarsa sonraki güncellemelerden etkilenmesin diye kopya gönderilir.
        private static EvaluationProgress Snapshot(EvaluationProgress state)
        {
            return new EvaluationProgress
            {
                CurrentModel = state.CurrentModel,
                Total = state.Total,
                Processed = state.Processed,
                Skipped = state.Skipped,
                Succeeded = state.Succeeded,
                Failed = state.Failed
            };
        }

        private record DatasetEntry(string ProjectFolder, string ProjectName, TodoItem Item);
    }
}
