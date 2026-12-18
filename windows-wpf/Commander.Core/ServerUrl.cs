using System.Text.RegularExpressions;

namespace Commander.Core;

public static class ServerUrl
{
    public const string Official = "https://edgame-api.officialgl.com";

    /// 같은 와이파이·내 컴퓨터 같은 사설 주소인가 (이런 주소는 https 가 아니라 http 로 연다)
    public static bool LooksLocal(string host)
    {
        host = host.ToLowerInvariant();
        if (host == "localhost" || host.EndsWith(".local") || host.EndsWith(".lan")) return true;
        var m = Regex.Match(host, @"^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$");
        if (!m.Success) return false;
        int a = int.Parse(m.Groups[1].Value), b = int.Parse(m.Groups[2].Value);
        return a == 10 || a == 127 || (a == 192 && b == 168) || (a == 172 && b >= 16 && b <= 31) || (a == 169 && b == 254);
    }

    /// "127.0.0.1:8806" 처럼 적어도 되도록 주소를 다듬는다. 사설 주소는 http, 그 밖은 https. 끝의 '/' 는 뗀다. 안 되면 null.
    public static string? Normalize(string? text)
    {
        var t = (text ?? "").Trim();
        if (t.Length == 0) return null;
        if (!t.Contains("://")) t = (LooksLocal(HostOf(t)) ? "http://" : "https://") + t;
        t = t.TrimEnd('/');
        if (!Uri.TryCreate(t, UriKind.Absolute, out var uri)) return null;
        if (uri.Scheme != "http" && uri.Scheme != "https") return null;
        if (string.IsNullOrEmpty(uri.Host)) return null;
        return uri.GetLeftPart(UriPartial.Authority);
    }

    private static string HostOf(string t)
    {
        var s = t.Split('/')[0];
        if (s.StartsWith('[')) { var end = s.IndexOf(']'); return end > 0 ? s[1..end] : s; }
        var colon = s.LastIndexOf(':');
        return colon > 0 && s.Count(c => c == ':') == 1 ? s[..colon] : s;
    }

    /// http(s) 주소를 ws(s) 주소로 바꾼다.
    public static string WebSocketBase(string server) =>
        server.StartsWith("https://") ? "wss://" + server[8..] : server.StartsWith("http://") ? "ws://" + server[7..] : server;
}

/// QR 이나 링크로 받은 서버 정보: commander://connect?url=<서버 주소>&name=<서버 이름>
public sealed record ConnectLink(string ServerUrl, string? Name)
{
    public static ConnectLink? Parse(string? link)
    {
        if (!Uri.TryCreate((link ?? "").Trim(), UriKind.Absolute, out var uri)) return null;
        if (!uri.Scheme.Equals("commander", StringComparison.OrdinalIgnoreCase) || !uri.Host.Equals("connect", StringComparison.OrdinalIgnoreCase)) return null;
        var query = System.Web.HttpUtility.ParseQueryString(uri.Query);
        var url = Core.ServerUrl.Normalize(query["url"]);
        if (url is null) return null;
        var name = query["name"]?.Trim();
        return new ConnectLink(url, string.IsNullOrEmpty(name) ? null : name);
    }

    /// 실행 인자에서 commander:// 링크를 찾는다
    public static string? FindInArgs(IEnumerable<string> args) =>
        args.FirstOrDefault(a => a.StartsWith("commander://", StringComparison.OrdinalIgnoreCase));
}

/// 같은 와이파이에서 찾은 서버 하나 (mDNS TXT 레코드: name, ip, port, ed)
public sealed record FoundServer(string Name, string Url, bool Expert)
{
    public static FoundServer? FromTxt(IReadOnlyDictionary<string, string> txt, string fallbackName)
    {
        if (!txt.TryGetValue("port", out var p) || !int.TryParse(p, out var port) || port < 1 || port > 65535) return null;
        if (!txt.TryGetValue("ip", out var ips)) return null;
        var ip = ips.Split(',').Select(s => s.Trim()).FirstOrDefault(s => s.Length > 0);
        if (ip is null || !System.Net.IPAddress.TryParse(ip, out var addr)) return null;
        ip = addr.ToString();
        var host = ip.Contains(':') ? $"[{ip}]" : ip;
        var name = txt.TryGetValue("name", out var n) && n.Length > 0 ? n : fallbackName;
        return new FoundServer(name, $"http://{host}:{port}", txt.TryGetValue("ed", out var ed) && ed == "expert");
    }
}
