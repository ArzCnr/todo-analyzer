
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using TodoAnalyzer.Core.Llm;
using TodoAnalyzer.Core.Messaging;
using TodoAnalyzer.Core.Options;
using TodoAnalyzer.Core.Services;

namespace TodoAnalyzer.Core
{
    public static class ServiceCollectionExtensions
    {
        // Api ve Worker, Core servislerini bu tek metotla kaydeder.
        public static IServiceCollection AddTodoAnalyzerCore(
            this IServiceCollection services,
            IConfiguration configuration,
            string contentRootPath)
        {
            services.Configure<DatasetOptions>(
                configuration.GetSection(DatasetOptions.SectionName));

            // Göreli yolu (ör. "ThesisData" veya "..\TodoAnalyzer.Api\ThesisData")
            // uygulamanın klasörüne göre tam yola çevir.
            services.PostConfigure<DatasetOptions>(options =>
            {
                if (!Path.IsPathRooted(options.RootPath))
                {
                    options.RootPath = Path.GetFullPath(
                        Path.Combine(contentRootPath, options.RootPath));
                }
            });

            services.Configure<GitHubOptions>(
                configuration.GetSection(GitHubOptions.SectionName));

            services.Configure<RabbitMqOptions>(
                configuration.GetSection(RabbitMqOptions.SectionName));

            services.Configure<OllamaOptions>(
                configuration.GetSection(OllamaOptions.SectionName));

            services.AddScoped<DatasetService>();
            services.AddScoped<TodoScannerService>();
            services.AddScoped<RepositoryAnalysisService>();
            services.AddHttpClient<GitHubRepositoryService>();
            services.AddHttpClient<OllamaClient>();
            services.AddScoped<GitHubCollectionService>();
            services.AddScoped<DatasetManifestService>();
            services.AddScoped<TodoEvaluationService>();

            // Durum tutmaz, her işlemde yeni bağlantı açar; tek örnek yeterli.
            services.AddSingleton<ICollectionJobStore, SqliteCollectionJobStore>();
            services.AddSingleton<ILlmEvaluationStore, SqliteLlmEvaluationStore>();
            services.AddSingleton<IEvaluationJobStore, SqliteEvaluationJobStore>();
            services.AddSingleton<IResourceSampleStore, SqliteResourceSampleStore>();

            // Tek connection/channel paylaşılır; bağlantı ilk mesajda açılır.
            // İki arayüz aynı nesneyi gösterir (forwarding); ayrı kayıt iki ayrı bağlantı açardı.
            services.AddSingleton<RabbitMqJobPublisher>();
            services.AddSingleton<ICollectionJobPublisher>(sp => sp.GetRequiredService<RabbitMqJobPublisher>());
            services.AddSingleton<IEvaluationJobPublisher>(sp => sp.GetRequiredService<RabbitMqJobPublisher>());

            return services;
        }
    }
}
