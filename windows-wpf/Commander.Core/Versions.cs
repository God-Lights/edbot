using System.Text.Json;
using System.Text.RegularExpressions;

namespace Commander.Core;

public static class Versions
{
    public static int[] Parts(string v) => Regex.Matches(v, @"\d+").Select(m => int.Parse(m.Value)).Take(4).ToArray();

    public static bool IsNewer(string candidate, string current)
    {
        var a = Parts(candidate); var b = Parts(current);
        for (var i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            var x = i < a.Length ? a[i] : 0; var y = i < b.Length ? b[i] : 0;
            if (x != y) return x > y;
        }
        return false;
    }

    /// 정식 버전(0.2.0)인가. 시험판(0.0.12, 0.2.0-test)은 아니다.
    public static bool IsRelease(string v) => Regex.IsMatch(v, @"^\d+\.\d+\.\d+$") && v != "0.0.0" && !v.StartsWith("0.0.");
}

public sealed record AppUpdate(string Version, string DownloadUrl);

/// 새 버전 안내만 한다 (코드 서명이 없어서 자동 설치는 안 한다). GitHub 릴리스 windows-v* 중 가장 새 정식판.
public static class Updater
{
    public const string ReleasesUrl = "https://api.github.com/repos/God-Lights/edbot/releases?per_page=30";

    public static AppUpdate? Pick(string releasesJson, string current)
    {
        try
        {
            using var doc = JsonDocument.Parse(releasesJson);
            AppUpdate? best = null;
            foreach (var r in doc.RootElement.EnumerateArray())
            {
                if (r.TryGetProperty("draft", out var d) && d.GetBoolean()) continue;
                if (r.TryGetProperty("prerelease", out var p) && p.GetBoolean()) continue;
                var tag = r.GetProperty("tag_name").GetString() ?? "";
                if (!tag.StartsWith("windows-v")) continue;
                var version = tag["windows-v".Length..];
                if (!IsRelease(version) || !Versions.IsNewer(version, current)) continue;
                var asset = r.GetProperty("assets").EnumerateArray()
                    .FirstOrDefault(a => Regex.IsMatch(a.GetProperty("name").GetString() ?? "", @"^COMMANDER-Setup-.+\.exe$"));
                if (asset.ValueKind != JsonValueKind.Object) continue;
                var url = asset.GetProperty("browser_download_url").GetString();
                if (url is null) continue;
                if (best is null || Versions.IsNewer(version, best.Version)) best = new AppUpdate(version, url);
            }
            return best;
        }
        catch { return null; }
    }

    private static bool IsRelease(string v) => Versions.IsRelease(v);
}
