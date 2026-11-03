
using System.Diagnostics;
using TodoAnalyzer.Core.Models;

namespace TodoAnalyzer.Core.Services;

public class RepositoryAnalysisService
{
    private TodoScannerService _todoScannerService;
    public RepositoryAnalysisService(TodoScannerService todoScannerService)
    {
        _todoScannerService = todoScannerService;
    }

    public async Task<string?> GetCommitShaAsync(string repositoryPath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            Arguments = "-C \"" + repositoryPath + "\" rev-parse HEAD",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process
        {
            StartInfo = startInfo
        };

        process.Start();

        var outputTask = process.StandardOutput.ReadToEndAsync();
        var errorTask = process.StandardError.ReadToEndAsync();

        await process.WaitForExitAsync();

        var output = await outputTask;
        await errorTask;

        if (process.ExitCode != 0)
            return null;

        return output.Trim();
    }

 
public async Task<string?> CloneRepositoryAsync(
    Repository repository,
    string destinationPath)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = "git",
            Arguments = $"clone --depth 1 --no-tags \"{repository.Url}\" \"{destinationPath}\"",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true
        };

        using var process = new Process
        {
            StartInfo = startInfo
        };

        try
        {
            process.Start();

            var outputTask = process.StandardOutput.ReadToEndAsync();
            var errorTask = process.StandardError.ReadToEndAsync();

            using var timeout = new CancellationTokenSource(
                TimeSpan.FromMinutes(3));

            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                    // İşlem zaten sonlanmış olabilir.
                }

                await process.WaitForExitAsync();

                await outputTask;
                await errorTask;

                return "Git clone işlemi 3 dakika içinde tamamlanmadı.";
            }

            var output = await outputTask;
            var error = await errorTask;

            if (process.ExitCode != 0)
            {
                return $"İndirme başarısız: {error}";
            }

            return null;
        }
        catch (Exception ex)
        {
            return $"Git işlemi sırasında hata oluştu: {ex.Message}";
        }
    }

    public TodoDataset ScanClonedRepository(string sourcePath,
    string projectName)
    {
        return _todoScannerService.ScanProject(
            sourcePath,
            projectName);
    }
}
