using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using Octokit;

namespace DCMS.WPF.Services;

public class AutoUpdateService
{
    private const string RepoOwner = "MohamedGamal-Ahmed";
    private const string RepoName = "DCMS";
    
    private readonly GitHubClient _client;
    private readonly HttpClient _httpClient;

    public AutoUpdateService()
    {
        _client = new GitHubClient(new ProductHeaderValue("DCMS-App"));
        _httpClient = new HttpClient();
    }

    /// <summary>
    /// Gets the current application version
    /// </summary>
    public Version GetCurrentVersion()
    {
        var assembly = Assembly.GetExecutingAssembly();
        var version = assembly.GetName().Version;
        return version ?? new Version("1.0.0");
    }

    /// <summary>
    /// Checks for updates on GitHub
    /// </summary>
    public async Task<UpdateInfo?> CheckForUpdatesAsync()
    {
        try
        {
            var releases = await _client.Repository.Release.GetAll(RepoOwner, RepoName);
            
            if (releases == null || releases.Count == 0)
                return null;

            var latestRelease = releases
                .Where(r => !r.Prerelease && !r.Draft)
                .OrderByDescending(r => r.PublishedAt)
                .FirstOrDefault();

            if (latestRelease == null)
                return null;

            // Parse version from tag (e.g., "v3.0.1" -> "3.0.1")
            var tagName = latestRelease.TagName.TrimStart('v', 'V');
            if (!Version.TryParse(tagName, out var latestVersion))
                return null;

            var currentVersion = GetCurrentVersion();

            if (latestVersion > currentVersion)
            {
                // Find the exe asset
                var exeAsset = latestRelease.Assets
                    .FirstOrDefault(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));

                return new UpdateInfo
                {
                    CurrentVersion = currentVersion,
                    LatestVersion = latestVersion,
                    ReleaseNotes = latestRelease.Body ?? "تحديث جديد متاح",
                    DownloadUrl = exeAsset?.BrowserDownloadUrl,
                    ReleaseName = latestRelease.Name ?? $"الإصدار {latestVersion}",
                    PublishedAt = latestRelease.PublishedAt?.DateTime ?? DateTime.Now
                };
            }

            return null;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error checking for updates: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Downloads the update file
    /// </summary>
    public async Task<string?> DownloadUpdateAsync(string downloadUrl, IProgress<int>? progress = null)
    {
        try
        {
            var tempPath = Path.Combine(Path.GetTempPath(), "DCMS_Update.exe");

            using var response = await _httpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead);
            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength ?? -1;
            var buffer = new byte[8192];
            var bytesRead = 0L;

            using var contentStream = await response.Content.ReadAsStreamAsync();
            using var fileStream = new FileStream(tempPath, System.IO.FileMode.Create, FileAccess.Write, FileShare.None, 8192, true);

            int read;
            while ((read = await contentStream.ReadAsync(buffer)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, read));
                bytesRead += read;

                if (totalBytes > 0 && progress != null)
                {
                    var percentage = (int)((bytesRead * 100) / totalBytes);
                    progress.Report(percentage);
                }
            }

            return tempPath;
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error downloading update: {ex.Message}");
            return null;
        }
    }

    /// <summary>
    /// Installs the update by replacing the current exe
    /// </summary>
    public void InstallUpdate(string updateFilePath)
    {
        try
        {
            var currentExePath = Process.GetCurrentProcess().MainModule?.FileName;
            if (string.IsNullOrEmpty(currentExePath))
            {
                throw new Exception("لم يتم العثور على مسار التطبيق");
            }

            // Create a batch script to:
            // 1. Wait for current app to close
            // 2. Replace the exe
            // 3. Start the new version
            // 4. Delete itself
            var batchScript = $@"
@echo off
timeout /t 3 /nobreak >nul
copy /y ""{updateFilePath}"" ""{currentExePath}""
start """" ""{currentExePath}""
del ""%~f0""
";

            var batchPath = Path.Combine(Path.GetTempPath(), "DCMS_Updater.bat");
            File.WriteAllText(batchPath, batchScript);

            // Start the batch script and exit the application
            var startInfo = new ProcessStartInfo
            {
                FileName = batchPath,
                CreateNoWindow = true,
                UseShellExecute = false,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            Process.Start(startInfo);
            
            // Close the application
            System.Windows.Application.Current.Shutdown();
        }
        catch (Exception ex)
        {
            throw new Exception($"فشل في تثبيت التحديث: {ex.Message}");
        }
    }
}

/// <summary>
/// Contains information about an available update
/// </summary>
public class UpdateInfo
{
    public Version CurrentVersion { get; set; } = new Version("1.0.0");
    public Version LatestVersion { get; set; } = new Version("1.0.0");
    public string ReleaseNotes { get; set; } = string.Empty;
    public string? DownloadUrl { get; set; }
    public string ReleaseName { get; set; } = string.Empty;
    public DateTime PublishedAt { get; set; }
}
