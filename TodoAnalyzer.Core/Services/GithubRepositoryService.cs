
using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TodoAnalyzer.Core.Models;
using TodoAnalyzer.Core.Options;

namespace TodoAnalyzer.Core.Services;

public class GitHubRepositoryService
{
    // GitHub arama API'si en fazla 1000 sonuç döndürür (10 sayfa x 100).
    public const int PageSize = 100;
    public const int MaxPageCount = 10;

    private const int MaxRateLimitRetries = 3;

    private readonly HttpClient _httpClient;

    public GitHubRepositoryService(
        HttpClient httpClient,
        IOptions<GitHubOptions> gitHubOptions)
    {
        _httpClient = httpClient;

        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            "TodoAnalyzer");

        // Token yoksa arama limiti dakikada 10 istektir; token ile 30.
        var token = gitHubOptions.Value.Token;

        if (!string.IsNullOrWhiteSpace(token))
        {
            _httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", token);
        }
    }

    // starsRange: GitHub yıldız koşulu, örneğin ">=10000" veya "5000..9999".
    // Arama 1000 sonuçla sınırlı olduğu için toplama, aramayı yıldız aralıklarına böler.
    public async Task<List<Repository>> GetRepositoriesAsync(
        string starsRange,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || page > MaxPageCount)
        {
            return new List<Repository>();
        }

        var url =
            "https://api.github.com/search/repositories" +
            $"?q=language:C%23+size:100..10000+stars:{starsRange}+fork:false" +
            "&sort=stars" +
            "&order=desc" +
            $"&per_page={PageSize}" +
            $"&page={page}";

        using var response = await SendWithRateLimitAsync(
            url,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        await using var stream =
            await response.Content.ReadAsStreamAsync(cancellationToken);

        using var document =
            await JsonDocument.ParseAsync(
                stream,
                cancellationToken: cancellationToken);

        // Aralığın ilk sayfasında toplam sonuç sayısını göster.
        // 1000'den fazlaysa bu aralıkta yalnızca en çok yıldızlı 1000 proje görülebilir.
        if (page == 1)
        {
            int totalCount = document.RootElement.GetProperty("total_count").GetInt32();

            Console.WriteLine(
                $"Yıldız aralığı {starsRange}: GitHub'da {totalCount} proje.");

            if (totalCount > PageSize * MaxPageCount)
            {
                Console.WriteLine(
                    $"UYARI: {starsRange} aralığında {PageSize * MaxPageCount}'den fazla sonuç var; " +
                    "yalnızca en çok yıldızlı ilk kısmı incelenebilir.");
            }
        }

        var repositories = new List<Repository>();

        foreach (var item in document.RootElement
                     .GetProperty("items")
                     .EnumerateArray())
        {
            repositories.Add(new Repository
            {
                Name = item.GetProperty("full_name").GetString() ?? "",
                Url = item.GetProperty("html_url").GetString() ?? "",
                Stars = item.GetProperty("stargazers_count").GetInt32(),
                SizeKb = item.GetProperty("size").GetInt32()
            });
        }

        return repositories;
    }

    private async Task<HttpResponseMessage> SendWithRateLimitAsync(
        string url,
        CancellationToken cancellationToken)
    {
        for (int attempt = 0; ; attempt++)
        {
            var response = await _httpClient.GetAsync(
                url,
                cancellationToken);

            bool isRateLimited =
                response.StatusCode is HttpStatusCode.Forbidden
                    or HttpStatusCode.TooManyRequests;

            if (!isRateLimited || attempt >= MaxRateLimitRetries)
            {
                return response;
            }

            var delay = GetRateLimitDelay(response);

            if (delay == null)
            {
                // Rate limit dışındaki 403 hatası; çağıran tarafa bırak.
                return response;
            }

            Console.WriteLine(
                $"GitHub rate limit'e takıldı. " +
                $"{delay.Value.TotalSeconds:F0} saniye bekleniyor...");

            response.Dispose();

            await Task.Delay(delay.Value, cancellationToken);
        }
    }

    private static TimeSpan? GetRateLimitDelay(HttpResponseMessage response)
    {
        if (response.Headers.RetryAfter?.Delta is TimeSpan retryAfter)
        {
            return retryAfter;
        }

        if (response.Headers.TryGetValues(
                "X-RateLimit-Remaining", out var remainingValues)
            && remainingValues.FirstOrDefault() == "0"
            && response.Headers.TryGetValues(
                "X-RateLimit-Reset", out var resetValues)
            && long.TryParse(resetValues.FirstOrDefault(), out var resetEpoch))
        {
            var resetTime = DateTimeOffset.FromUnixTimeSeconds(resetEpoch);
            var delay = resetTime - DateTimeOffset.UtcNow;

            // Saat farklarına karşı küçük bir pay bırak.
            return delay > TimeSpan.Zero
                ? delay + TimeSpan.FromSeconds(2)
                : TimeSpan.FromSeconds(2);
        }

        return null;
    }
}
