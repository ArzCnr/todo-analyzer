using Microsoft.Extensions.Options;
using TodoAnalyzer.Core;
using TodoAnalyzer.Core.Options;
using TodoAnalyzer.Core.Services;
using TodoAnalyzer.Worker;

var builder = Host.CreateApplicationBuilder(args);

// Core servisleri (GitHub, tarama, manifest, toplama, iş deposu) ve ayarları.
builder.Services.AddTodoAnalyzerCore(
    builder.Configuration,
    builder.Environment.ContentRootPath);

builder.Services.AddHostedService<CollectionJobConsumer>();

// Toplu LLM değerlendirme işlerini (evaluation-jobs kuyruğu) dinler.
builder.Services.AddHostedService<EvaluationJobConsumer>();

// Değerlendirme sürerken 2 saniyede bir GPU/VRAM/RAM ölçer.
builder.Services.AddHttpClient<ResourceReader>();
builder.Services.AddHostedService<ResourceSampler>();

var host = builder.Build();

// Temp klasörünü yalnızca klonlamayı yapan Worker kullanır.
// Açılışta önceki çalıştırmalardan kalan geçici klonları temizle.
var datasetOptions = host.Services
    .GetRequiredService<IOptions<DatasetOptions>>()
    .Value;

DirectoryCleaner.CleanDirectoryContents(
    Path.Combine(datasetOptions.RootPath, "Temp"));

host.Run();
