using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Commander.Core;

public class ApiException : Exception
{
    public int Status { get; }
    public ApiException(int status, string message) : base(message) { Status = status; }
}

public sealed class UnauthorizedException : ApiException
{
    public UnauthorizedException() : base(401, "unauthorized") { }
}

/// 서버의 HTTP API. 로그인 토큰은 쿠키가 아니라 Authorization: Bearer 로 보낸다 (iOS 앱과 같다).
public sealed class ApiClient
{
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromSeconds(10) };
    private readonly HttpClient _http;
    public string BaseUrl { get; }
    public string? Token { get; }

    public ApiClient(string baseUrl, string? token = null, HttpClient? http = null)
    {
        BaseUrl = baseUrl.TrimEnd('/');
        Token = token;
        _http = http ?? SharedHttp;
    }

    internal async Task<(string Body, int Status)> SendAsync(HttpMethod method, string path, CancellationToken ct = default)
    {
        using var req = new HttpRequestMessage(method, BaseUrl + path);
        if (Token is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", Token);
        if (method == HttpMethod.Post) req.Content = new ByteArrayContent(Array.Empty<byte>());
        using var res = await _http.SendAsync(req, ct).ConfigureAwait(false);
        var body = await res.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return (body, (int)res.StatusCode);
    }

    private static bool Ok(int s) => s >= 200 && s < 300;

    private async Task<T> GetAsync<T>(string path, CancellationToken ct, bool needsAuth = false)
    {
        var (body, status) = await SendAsync(HttpMethod.Get, path, ct).ConfigureAwait(false);
        if (status == 401) throw new UnauthorizedException();
        if (!Ok(status)) throw new ApiException(status, $"HTTP {status}");
        return Json.Parse<T>(body) ?? throw new ApiException(status, "bad response");
    }

    /// 서버의 이름·환경·로그인 방식 등. /api/server 가 없는 오래된 서버면 null.
    public async Task<ServerInfo?> ServerInfoAsync(CancellationToken ct = default)
    {
        var (body, status) = await SendAsync(HttpMethod.Get, "/api/server", ct).ConfigureAwait(false);
        return Ok(status) ? Json.Parse<ServerInfo>(body) : null;
    }

    public Task<ChessCatalog> ChessCatalogAsync(CancellationToken ct = default) => GetAsync<ChessCatalog>("/api/chess", ct);

    /// 방 정보. 없는 방이면 null.
    public async Task<RoomInfo?> RoomAsync(string code, CancellationToken ct = default)
    {
        var (body, status) = await SendAsync(HttpMethod.Get, "/api/rooms/" + Uri.EscapeDataString(code.Trim().ToUpperInvariant()), ct).ConfigureAwait(false);
        if (status == 404) return null;
        if (!Ok(status)) throw new ApiException(status, $"HTTP {status}");
        return Json.Parse<RoomInfo>(body);
    }

    private sealed record Created(string Code);

    /// 새 방을 만들고 4자리 코드를 돌려준다. 게스트 방·무한 모드를 고를 수 있다.
    public async Task<string> CreateRoomAsync(bool guest = false, bool mobius = false, CancellationToken ct = default)
    {
        var query = string.Join("&", new[] { guest ? "guest=1" : null, mobius ? "mobius=1" : null }.Where(x => x is not null));
        var (body, status) = await SendAsync(HttpMethod.Post, query.Length == 0 ? "/api/rooms" : "/api/rooms?" + query, ct).ConfigureAwait(false);
        if (status == 401) throw new UnauthorizedException();
        if (!Ok(status)) throw new ApiException(status, $"HTTP {status}");
        var created = Json.Parse<Created>(body);
        if (string.IsNullOrEmpty(created?.Code)) throw new ApiException(status, "bad response");
        return created.Code;
    }

    /// 빠른 대전 줄에 선다. 비슷한 레이팅의 상대가 있으면 바로 방 코드가 온다.
    public async Task<MatchTicket> MatchJoinAsync(string name, CancellationToken ct = default)
    {
        var (body, status) = await SendAsync(HttpMethod.Post, "/api/match/join?name=" + Uri.EscapeDataString(name), ct).ConfigureAwait(false);
        if (status == 401) throw new UnauthorizedException();
        if (!Ok(status)) throw new ApiException(status, $"HTTP {status}");
        return Json.Parse<MatchTicket>(body) ?? throw new ApiException(status, "bad response");
    }

    /// 기다리는 중인지, 짝이 지어졌는지. 표가 없어졌으면 null.
    public async Task<MatchTicket?> MatchPollAsync(string ticket, CancellationToken ct = default)
    {
        var (body, status) = await SendAsync(HttpMethod.Get, "/api/match/poll?ticket=" + Uri.EscapeDataString(ticket), ct).ConfigureAwait(false);
        if (status == 404) return null;
        if (!Ok(status)) throw new ApiException(status, $"HTTP {status}");
        return Json.Parse<MatchTicket>(body);
    }

    public async Task MatchCancelAsync(string ticket)
    {
        try { await SendAsync(HttpMethod.Post, "/api/match/cancel?ticket=" + Uri.EscapeDataString(ticket)).ConfigureAwait(false); } catch { /* 줄에서 나오지 못해도 곧 만료된다 */ }
    }

    private sealed record EntriesBody(LeaderboardEntry[] Entries);
    private sealed record StatsBody(PlayerStats? Stats);

    public async Task<LeaderboardEntry[]> LeaderboardAsync(int limit = 20, CancellationToken ct = default) =>
        (await GetAsync<EntriesBody>($"/api/leaderboard?limit={limit}", ct).ConfigureAwait(false)).Entries;

    public async Task<PlayerStats?> MyStatsAsync(CancellationToken ct = default) =>
        (await GetAsync<StatsBody>("/api/me/stats", ct).ConfigureAwait(false)).Stats;
}

/// GL Account 로그인(기기 로그인). 브라우저에서 로그인하는 동안 앱이 기다렸다가 토큰을 받는다.
/// 로그인·회원가입 화면은 account.officialgl.com 에서 처리하고 앱에서는 만들지 않는다.
public sealed class AuthClient
{
    private readonly ApiClient _api;
    private readonly HttpClient? _http;
    public AuthClient(string baseUrl, HttpClient? http = null) { _http = http; _api = new ApiClient(baseUrl, null, http); }

    public sealed class LoginStartException : Exception
    {
        public string? Detail { get; }
        public LoginStartException(string message, string? detail) : base(string.IsNullOrEmpty(detail) ? message : $"{message} ({detail})") { Detail = detail; }
    }

    private sealed record Reason(string? Message, string? Detail);

    public async Task<LoginStart> StartAsync(CancellationToken ct = default)
    {
        var (body, status) = await _api.SendAsync(HttpMethod.Post, "/api/auth/start", ct).ConfigureAwait(false);
        if (status < 200 || status >= 300)
        {
            var reason = Json.Parse<Reason>(body);
            if (!string.IsNullOrEmpty(reason?.Message)) throw new LoginStartException(reason.Message, reason.Detail);
            throw new ApiException(status, $"HTTP {status}");
        }
        var start = Json.Parse<LoginStart>(body);
        if (start is null || string.IsNullOrEmpty(start.LoginId)) throw new ApiException(status, "bad response");
        return start;
    }

    public abstract record LoginPoll
    {
        public sealed record Pending : LoginPoll;
        /// 로그인 요청이 만료되었거나 없다.
        public sealed record Expired : LoginPoll;
        /// 승인됨. 게임 세션 토큰은 이 순간에 한 번만 받는다.
        public sealed record Approved(string Token, AuthUser User) : LoginPoll;
    }

    private sealed record PollBody(string? Token, AuthUser? User);

    public async Task<LoginPoll> PollAsync(string loginId, CancellationToken ct = default)
    {
        var (body, status) = await _api.SendAsync(HttpMethod.Get, "/api/auth/poll?id=" + Uri.EscapeDataString(loginId), ct).ConfigureAwait(false);
        if (status == 404) return new LoginPoll.Expired();
        if (status == 202) return new LoginPoll.Pending();
        if (status < 200 || status >= 300) throw new ApiException(status, $"HTTP {status}");
        var b = Json.Parse<PollBody>(body);
        if (b is null || string.IsNullOrEmpty(b.Token) || b.User is null) throw new ApiException(status, "bad response");
        return new LoginPoll.Approved(b.Token, b.User);
    }

    /// 일시적인 네트워크 오류는 다시 시도해도 된다.
    public static bool IsTransient(Exception e) => e switch
    {
        HttpRequestException => true,
        TaskCanceledException => true, // 시간 초과
        ApiException a => a.Status >= 500,
        _ => false,
    };

    /// 브라우저에서 승인할 때까지 기다린다. 일시적인 오류는 계속 다시 시도하고, 연달아 maxFailures 번 실패하면 그 오류를 던진다.
    public async Task<LoginPoll> WaitForApprovalAsync(string loginId, TimeSpan timeout, TimeSpan? interval = null, int maxFailures = 30,
        Func<TimeSpan, CancellationToken, Task>? delay = null, Func<DateTime>? now = null, CancellationToken ct = default)
    {
        var wait = interval ?? TimeSpan.FromSeconds(2);
        delay ??= (t, c) => Task.Delay(t, c);
        now ??= () => DateTime.UtcNow;
        var deadline = now() + timeout;
        var failures = 0;
        while (now() < deadline)
        {
            ct.ThrowIfCancellationRequested();
            await delay(wait, ct).ConfigureAwait(false);
            try
            {
                var r = await PollAsync(loginId, ct).ConfigureAwait(false);
                switch (r)
                {
                    case LoginPoll.Pending: failures = 0; break;
                    default: return r;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception e)
            {
                failures++;
                if (!IsTransient(e) || failures >= maxFailures) throw;
            }
        }
        return new LoginPoll.Expired();
    }

    private sealed record MeBody(AuthUser User);

    /// 토큰이 아직 유효한지 확인하고 사용자를 돌려준다. 만료되었으면 null.
    public async Task<AuthUser?> MeAsync(string token, CancellationToken ct = default)
    {
        var api = new ApiClient(_api.BaseUrl, token, _http);
        var (body, status) = await api.SendAsync(HttpMethod.Get, "/api/auth/me", ct).ConfigureAwait(false);
        if (status == 401) return null;
        if (status < 200 || status >= 300) throw new ApiException(status, $"HTTP {status}");
        return Json.Parse<MeBody>(body)?.User;
    }

    public async Task LogoutAsync(string token)
    {
        try { await new ApiClient(_api.BaseUrl, token, _http).SendAsync(HttpMethod.Post, "/api/auth/logout").ConfigureAwait(false); } catch { }
    }
}
