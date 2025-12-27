using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Json;
using System.Reflection;
using System.Text.Json.Serialization;

namespace DCMS.WPF.Services;

public class UpdateInfo
{
    public bool IsUpdateAvailable { get; set; }
    public string LatestVersion { get; set; } = string.Empty;
    public string DownloadUrl { get; set; } = string.Empty;
    public string ReleaseNotes { get; set; } = string.Empty;
}

public class UpdateService
{
    private const string Owner = "MohamedGamal-Ahmed";
    private const string Repo = "DCMS";
    
    public async Task<UpdateInfo> CheckForUpdatesAsync()
    {
        var result = new UpdateInfo();
        
        try
        {
            using var client = new HttpClient();
            client.DefaultRequestHeaders.UserAgent.ParseAdd("DCMS-Client");

            var url = $"https://api.github.com/repos/{Owner}/{Repo}/releases/latest";
            var response = await client.GetFromJsonAsync<GitHubRelease>(url);

            if (response != null && !string.IsNullOrEmpty(response.TagName))
            {
                var currentVersion = Assembly.GetExecutingAssembly().GetName().Version;
                var latestVersionStr = response.TagName.StartsWith("v") ? response.TagName.Substring(1) : response.TagName;

                if (Version.TryParse(latestVersionStr, out var latestVersion))
                {
                    result.LatestVersion = latestVersion.ToString();
                    result.ReleaseNotes = response.Body;
                    result.DownloadUrl = response.HtmlUrl;

                    if (latestVersion > currentVersion)
                    {
                        result.IsUpdateAvailable = true;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Update Check Failed: {ex.Message}");
        }

        return result;
    }

    // Helper class for JSON deserialization
    private class GitHubRelease
    {
        [JsonPropertyName("tag_name")]
        public string TagName { get; set; } = string.Empty;

        [JsonPropertyName("body")]
        public string Body { get; set; } = string.Empty;

        [JsonPropertyName("html_url")]
        public string HtmlUrl { get; set; } = string.Empty;
    }
}
