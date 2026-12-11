using System.Text.Json;

namespace Commander.Core;

public sealed record RecentServer(string Url, string? Name);

/// 최근에 간 서버 (최대 6개, 가장 최근이 앞). 파일이 깨져 있으면 빈 목록으로 본다.
public sealed class RecentServers
{
    public const int Max = 6;
    private readonly string _file;
    public RecentServers(string file) => _file = file;

    public IReadOnlyList<RecentServer> List()
    {
        try
        {
            var list = JsonSerializer.Deserialize<List<RecentServer>>(File.ReadAllText(_file), Json.Options);
            return list?.Where(s => !string.IsNullOrEmpty(s.Url)).Take(Max).ToList() ?? new();
        }
        catch { return Array.Empty<RecentServer>(); }
    }

    public void Remember(string url, string? name)
    {
        var rest = List().Where(s => s.Url != url).ToList();
        var old = List().FirstOrDefault(s => s.Url == url);
        rest.Insert(0, new RecentServer(url, name ?? old?.Name));
        Save(rest.Take(Max).ToList());
    }

    public void Forget(string url) => Save(List().Where(s => s.Url != url).ToList());

    private void Save(List<RecentServer> list)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file))!);
            var tmp = _file + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(list, Json.Options));
            File.Move(tmp, _file, true);
        }
        catch { /* 저장하지 못해도 게임에는 영향이 없다 */ }
    }
}

/// 로그인 토큰을 서버 주소별로 저장한다. Windows 에서는 DPAPI(현재 사용자 전용)로 암호화한다.
public interface ITokenStore
{
    string? Load(string serverUrl);
    void Save(string serverUrl, string token);
    void Clear(string serverUrl);
}

public sealed class MemoryTokenStore : ITokenStore
{
    private readonly Dictionary<string, string> _tokens = new();
    public string? Load(string serverUrl) => _tokens.GetValueOrDefault(serverUrl);
    public void Save(string serverUrl, string token) => _tokens[serverUrl] = token;
    public void Clear(string serverUrl) => _tokens.Remove(serverUrl);
}

/// 파일 하나에 서버별 토큰을 둔다. protect/unprotect 로 암호화를 끼울 수 있다 (앱은 DPAPI 를 넣는다).
public sealed class FileTokenStore : ITokenStore
{
    private readonly string _file;
    private readonly Func<byte[], byte[]> _protect;
    private readonly Func<byte[], byte[]> _unprotect;

    public FileTokenStore(string file, Func<byte[], byte[]>? protect = null, Func<byte[], byte[]>? unprotect = null)
    {
        _file = file;
        _protect = protect ?? (b => b);
        _unprotect = unprotect ?? (b => b);
    }

    private Dictionary<string, string> Read()
    {
        try
        {
            var json = System.Text.Encoding.UTF8.GetString(_unprotect(File.ReadAllBytes(_file)));
            return JsonSerializer.Deserialize<Dictionary<string, string>>(json) ?? new();
        }
        catch { return new(); }
    }

    private void Write(Dictionary<string, string> map)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file))!);
            File.WriteAllBytes(_file, _protect(System.Text.Encoding.UTF8.GetBytes(JsonSerializer.Serialize(map))));
        }
        catch { /* 저장 실패: 다음에 다시 로그인하면 된다 */ }
    }

    public string? Load(string serverUrl) => Read().GetValueOrDefault(serverUrl);
    public void Save(string serverUrl, string token) { var m = Read(); m[serverUrl] = token; Write(m); }
    public void Clear(string serverUrl) { var m = Read(); if (m.Remove(serverUrl)) Write(m); }
}
