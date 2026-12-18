using System.Net.WebSockets;
using System.Text;

namespace Commander.Core;

public abstract record NetEvent
{
    public sealed record Connected(string PlayerId, RoomSnapshot Room, bool Reconnected) : NetEvent;
    public sealed record State(RoomSnapshot Room) : NetEvent;
    public sealed record Error(string Code, string Message) : NetEvent;
    public sealed record Reconnecting(int Attempt) : NetEvent;
    public sealed record Disconnected(string Reason) : NetEvent;
}

public static class ErrorCodes
{
    /// 다시 시도해도 소용없는 오류
    public static readonly HashSet<string> Fatal = new() { "room_full", "room_not_found", "unauthorized", "game_in_progress", "spectate_unavailable", "room_closed" };

    private static readonly Dictionary<string, string> Text = new()
    {
        ["room_full"] = "방이 가득 찼어요.",
        ["game_in_progress"] = "이미 게임이 진행 중인 방이에요.",
        ["room_not_found"] = "방을 찾을 수 없어요. 코드를 확인해 보세요.",
        ["not_in_lobby"] = "로비에서만 할 수 있어요.",
        ["wrong_phase"] = "지금 단계에서는 할 수 없어요.",
        ["unauthorized"] = "로그인이 필요해요.",
        ["shop_empty"] = "이미 산 칸이에요.",
        ["not_enough_gold"] = "골드가 부족해요.",
        ["invalid_slot"] = "없는 상점 칸이에요.",
        ["bench_full"] = "대기석이 가득 찼어요. 팔거나 판에 올려 주세요.",
        ["unit_not_found"] = "그 기물이 없어요.",
        ["invalid_cell"] = "놓을 수 없는 칸이에요.",
        ["deploy_full"] = "판에 올릴 수 있는 기물 수를 넘었어요.",
        ["no_resources"] = "이 판에는 자원 시스템이 없어요.",
        ["market_empty"] = "살 수 없는 재료예요.",
        ["market_sold"] = "이번 라운드에는 이미 시장에서 샀어요.",
        ["no_material"] = "그 재료가 없어요.",
        ["no_free_smelter"] = "빈 재련대가 없어요. 다음 라운드에 무기가 나와요.",
        ["no_weapon"] = "그 무기가 없어요.",
        ["room_closed"] = "방이 닫혔어요.",
        ["invalid_recipe"] = "그 둘은 합칠 수 없어요. (조합 도감을 확인해 보세요)",
        ["spectate_unavailable"] = "이 방은 관전할 수 없어요. (연습·전체 대전 방이거나 없는 방이에요)",
    };

    public static string Describe(string code, string? fallback = null) => Text.TryGetValue(code, out var t) ? t : (string.IsNullOrEmpty(fallback) ? code : fallback);
}

public sealed class ConnectionOptions
{
    public int MaxReconnectAttempts = 8;
    public double[] ReconnectBackoffSeconds = { 0.5, 1, 2, 4, 8 };
    public double PingIntervalSeconds = 5;
}

/// 방 하나에 대한 연결. 끊기면 저장해 둔 토큰으로 자동으로 다시 접속한다(자리를 되찾는다).
public sealed class RoomConnection : IAsyncDisposable
{
    private readonly ConnectionOptions _options;
    private readonly Func<long> _nowMs;
    private CancellationTokenSource? _cts;
    private Task? _run;
    private ClientWebSocket? _socket;
    private string _base = "", _code = "", _name = "";
    private string? _authToken, _roomToken, _guestId;
    private bool _spectate, _fatal;
    private int _attempt;
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public event Action<NetEvent>? Event;
    public string? PlayerId { get; private set; }
    public RoomSnapshot? Room { get; private set; }
    public ServerClock Clock { get; } = new();

    public RoomConnection(ConnectionOptions? options = null, Func<long>? nowMs = null)
    {
        _options = options ?? new ConnectionOptions();
        _nowMs = nowMs ?? ServerClock.NowMs;
    }

    /// 서버 시각 기준으로 단계가 끝날 때까지 남은 ms
    public long? RemainingMs() => Clock.RemainingMs(Room?.PhaseEndsAt, _nowMs());

    /// 방에 접속한다. 이미 접속 중이면 먼저 끊는다. guest: GL 로그인 없이 게스트 방에 들어올 때(학번 + 이름). level: 봇 난이도(easy|normal|hard).
    public void Start(string serverUrl, string roomCode, string name, string? authToken, string? guestStudentId = null, bool spectate = false, string level = "")
    {
        Stop();
        _base = ServerUrl.WebSocketBase(serverUrl.TrimEnd('/'));
        _code = roomCode.Trim().ToUpperInvariant();
        _name = name;
        _authToken = authToken;
        _guestId = guestStudentId;
        _spectate = spectate;
        _level = level;
        _roomToken = null; PlayerId = null; Room = null; _fatal = false; _attempt = 0;
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _run = Task.Run(() => RunAsync(ct));
    }

    private string _level = "";

    public void Stop()
    {
        var cts = _cts; _cts = null;
        if (cts is null) return;
        cts.Cancel();
        try { _socket?.Abort(); } catch { }
    }

    public async ValueTask DisposeAsync()
    {
        Stop();
        if (_run is not null) { try { await _run.ConfigureAwait(false); } catch { } }
    }

    private Uri BuildUri()
    {
        var q = new List<string> { "name=" + Uri.EscapeDataString(_name) };
        if (_guestId is not null) q.Add("guest=" + Uri.EscapeDataString(_guestId));
        if (_spectate) q.Add("spectate=1");
        if (_level.Length > 0) q.Add("level=" + Uri.EscapeDataString(_level));
        if (!string.IsNullOrEmpty(_roomToken)) q.Add("token=" + Uri.EscapeDataString(_roomToken));
        return new Uri($"{_base}/ws/{_code}?{string.Join("&", q)}");
    }

    private async Task RunAsync(CancellationToken ct)
    {
        var reason = "stopped";
        while (!ct.IsCancellationRequested)
        {
            if (_attempt > 0) Event?.Invoke(new NetEvent.Reconnecting(_attempt));
            var socket = new ClientWebSocket();
            if (_authToken is not null) socket.Options.SetRequestHeader("Authorization", "Bearer " + _authToken);
            _socket = socket;
            Task? pinger = null;
            using var pingCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            try
            {
                await socket.ConnectAsync(BuildUri(), ct).ConfigureAwait(false);
                pinger = Task.Run(async () =>
                {
                    try
                    {
                        while (!pingCts.IsCancellationRequested)
                        {
                            await Task.Delay(TimeSpan.FromSeconds(_options.PingIntervalSeconds), pingCts.Token).ConfigureAwait(false);
                            await SendAsync(MessageCodec.Ping(_nowMs())).ConfigureAwait(false);
                        }
                    }
                    catch { }
                });
                var buffer = new byte[64 * 1024];
                while (socket.State == WebSocketState.Open)
                {
                    using var ms = new MemoryStream();
                    WebSocketReceiveResult r;
                    do
                    {
                        r = await socket.ReceiveAsync(buffer, ct).ConfigureAwait(false);
                        if (r.MessageType == WebSocketMessageType.Close) break;
                        ms.Write(buffer, 0, r.Count);
                    } while (!r.EndOfMessage);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    if (r.MessageType == WebSocketMessageType.Text) Handle(Encoding.UTF8.GetString(ms.ToArray()));
                }
            }
            catch (Exception) when (!ct.IsCancellationRequested) { /* 연결 실패나 끊김: 아래에서 다시 시도할지 정한다 */ }
            catch (OperationCanceledException) { }
            catch (Exception) { }
            pingCts.Cancel();
            try { socket.Abort(); socket.Dispose(); } catch { }
            _socket = null;

            if (ct.IsCancellationRequested) break;
            if (_fatal) { reason = "fatal"; break; }
            _attempt++;
            if (_attempt > _options.MaxReconnectAttempts) { reason = "gave_up"; break; }
            var backoff = _options.ReconnectBackoffSeconds[Math.Min(_attempt - 1, _options.ReconnectBackoffSeconds.Length - 1)];
            try { await Task.Delay(TimeSpan.FromSeconds(backoff), ct).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
        }
        Event?.Invoke(new NetEvent.Disconnected(reason));
    }

    private void Handle(string text)
    {
        var msg = MessageCodec.Parse(text);
        switch (msg)
        {
            case ServerMessage.Welcome w:
                var reconnected = _roomToken is not null;
                PlayerId = w.PlayerId; _roomToken = w.Token; Room = w.Room; _attempt = 0;
                Clock.Observe(w.Room.ServerTime, _nowMs());
                Event?.Invoke(new NetEvent.Connected(w.PlayerId, w.Room, reconnected));
                break;
            case ServerMessage.State s:
                Room = s.Room;
                Clock.Observe(s.Room.ServerTime, _nowMs());
                Event?.Invoke(new NetEvent.State(s.Room));
                break;
            case ServerMessage.Error e:
                if (ErrorCodes.Fatal.Contains(e.Code)) _fatal = true;
                Event?.Invoke(new NetEvent.Error(e.Code, e.Message));
                break;
        }
    }

    public async Task<bool> SendAsync(string text)
    {
        var socket = _socket;
        if (socket is null || socket.State != WebSocketState.Open) return false;
        await _sendLock.WaitAsync().ConfigureAwait(false);
        try
        {
            await socket.SendAsync(Encoding.UTF8.GetBytes(text), WebSocketMessageType.Text, true, CancellationToken.None).ConfigureAwait(false);
            return true;
        }
        catch { return false; }
        finally { _sendLock.Release(); }
    }

    public Task<bool> ReadyAsync(bool ready) => SendAsync(MessageCodec.Ready(ready));
    public Task<bool> BuyAsync(int slot) => SendAsync(MessageCodec.Buy(slot));
    public Task<bool> SellAsync(string uid) => SendAsync(MessageCodec.Sell(uid));
    public Task<bool> RerollAsync() => SendAsync(MessageCodec.Reroll());
    public Task<bool> DeployAsync(string uid, int col, int row) => SendAsync(MessageCodec.Deploy(uid, col, row));
    public Task<bool> BenchAsync(string uid) => SendAsync(MessageCodec.Bench(uid));
    public Task<bool> MarketAsync(int slot) => SendAsync(MessageCodec.Market(slot));
    public Task<bool> SmeltAsync(string material) => SendAsync(MessageCodec.Smelt(material));
    public Task<bool> EquipAsync(string weaponId, string uid) => SendAsync(MessageCodec.Equip(weaponId, uid));
    public Task<bool> UnequipAsync(string uid) => SendAsync(MessageCodec.Unequip(uid));
    public Task<bool> CombineAsync(ChessItem a, ChessItem b) => SendAsync(MessageCodec.Combine(a, b));
    public Task<bool> GeneAsync(string uid, string to) => SendAsync(MessageCodec.Gene(uid, to));
    public Task<bool> DoneAsync() => SendAsync(MessageCodec.Done());
    public Task<bool> SurrenderAsync() => SendAsync(MessageCodec.Surrender());
}
