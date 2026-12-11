using System.Diagnostics;
using System.IO;
using Commander.Core;

namespace Commander.App;

public enum ConnStatus { Idle, Connecting, Connected, Reconnecting }

/// 앱 전체의 상태와 행동. 화면은 이것만 보고 그린다. 서버와의 통신은 Commander.Core 가 맡는다. (iOS 의 AppModel 과 같은 역할)
public sealed class AppModel
{
    private readonly Action<Action> _post;
    private readonly string _dataDir;
    private readonly ITokenStore _tokens;
    public RecentServers Recent { get; }

    public AppModel(Action<Action> post, string dataDir, ITokenStore tokens)
    {
        _post = post; _dataDir = dataDir; _tokens = tokens;
        Recent = new RecentServers(Path.Combine(dataDir, "recent-servers.json"));
        PlayerName = LoadSetting("name") ?? "Player";
        Conn.Event += e => _post(() => OnNet(e));
    }

    /// 화면이 다시 그려야 할 때 부른다
    public event Action? Changed;
    public void Notify() => Changed?.Invoke();

    // ---- 서버·로그인 ----
    public string? ServerUrl { get; private set; }
    public string? ServerName { get; private set; }
    public ServerInfo? Info { get; private set; }
    public ChessCatalog? Catalog { get; private set; }
    public AuthUser? User { get; private set; }
    public string? AuthToken { get; private set; }
    public bool LoggingIn { get; private set; }
    public string PlayerName { get; set; }
    public string DisplayName => User?.Nickname ?? PlayerName;
    private CancellationTokenSource? _loginCts;

    // ---- 방 ----
    public RoomConnection Conn { get; } = new();
    public RoomSnapshot? Room { get; private set; }
    public string? MyId { get; private set; }
    public ConnStatus Status { get; private set; } = ConnStatus.Idle;
    public string? Message { get; private set; }
    public string? CreatedRoomCode { get; private set; }
    public string QuickText { get; private set; } = "";
    private string? _quickTicket;
    private CancellationTokenSource? _quickCts;
    public bool Busy { get; private set; }

    // ---- 준비 화면의 선택 ----
    public string? SelUid { get; set; }
    public string? SelWeapon { get; set; }
    public bool CombineMode { get; set; }
    public ChessItem? CombineFirst { get; set; }
    /// 이번 판에서 본 전투 (라운드 -> 전투). 결과 화면의 요약에 쓴다.
    public Dictionary<int, ChessCombatSnapshot> Rounds { get; } = new();

    public PublicPlayer? Me => Room?.Player(MyId);
    public int Seat => Me?.Seat ?? 0;
    public ChessSnapshot? Chess => Room?.Chess;

    // ---- 설정 ----
    private string? LoadSetting(string key)
    {
        try { return File.ReadAllText(Path.Combine(_dataDir, "setting-" + key + ".txt")).Trim(); } catch { return null; }
    }

    public void SaveSetting(string key, string value)
    {
        try { Directory.CreateDirectory(_dataDir); File.WriteAllText(Path.Combine(_dataDir, "setting-" + key + ".txt"), value); } catch { }
    }

    public void Toast(string text)
    {
        Message = text;
        Notify();
        var mine = text;
        _ = Task.Delay(4000).ContinueWith(_ => _post(() => { if (Message == mine) { Message = null; Notify(); } }));
    }

    // ---- 도감 도우미 ----
    public ChessUnitInfo? Unit(string id) => Catalog?.Units.FirstOrDefault(u => u.Id == id);
    public ChessMaterialInfo? Material(string id) => Catalog?.Materials.FirstOrDefault(m => m.Id == id);
    public ChessWeaponInfo? Weapon(string id) => Catalog is null ? null : Crafting.WeaponInfo(id, Catalog.Weapons);
    public ChessSynergyInfo? Synergy(string id) => Catalog?.Synergies.FirstOrDefault(s => s.Id == id);
    public string ItemName(ChessItem i) => i.Kind == ChessItem.ItemKind.Material ? Material(i.Id)?.NameKo ?? i.Id : Weapon(i.Id)?.NameKo ?? i.Id;

    public ChessUnitDisplay Display(string defId, int star, bool armed = false)
    {
        var info = Unit(defId);
        return new ChessUnitDisplay(defId, info?.NameKo ?? defId, info?.Piece ?? "pawn", info?.Cost ?? 1, star, armed);
    }

    // ---- 서버 고르기 ----

    /// 서버를 고른다: 서버 정보와 도감을 읽고, 저장해 둔 로그인이 있으면 되살린다.
    public async Task<bool> SelectServerAsync(string url, string? name)
    {
        var clean = ServerUrl_.Normalize(url);
        if (clean is null) { Toast("서버 주소를 확인해 주세요"); return false; }
        Busy = true; Notify();
        try
        {
            var api = new ApiClient(clean);
            var info = await api.ServerInfoAsync().ConfigureAwait(true);
            ServerUrl = clean;
            ServerName = name ?? info?.Name;
            Info = info;
            Catalog = null;
            User = null;
            AuthToken = _tokens.Load(clean);
            Recent.Remember(clean, ServerName);
            if (info is { IsCompatible: false }) Toast("서버가 더 새로운 버전이에요. 앱을 업데이트해 주세요.");
            try { Catalog = await api.ChessCatalogAsync().ConfigureAwait(true); } catch { /* 게임 화면에서 다시 시도 */ }
            if (AuthToken is not null) await RestoreLoginAsync().ConfigureAwait(true);
            return true;
        }
        catch (Exception e)
        {
            Toast("서버에 연결할 수 없어요: " + e.Message);
            return false;
        }
        finally { Busy = false; Notify(); }
    }

    public void LeaveServer()
    {
        LeaveRoom();
        _loginCts?.Cancel();
        ServerUrl = null; ServerName = null; Info = null; Catalog = null; User = null; AuthToken = null; LoggingIn = false;
        Notify();
    }

    // ---- 로그인 (GL 계정: 브라우저에서 승인하는 기기 로그인) ----

    private async Task RestoreLoginAsync()
    {
        if (ServerUrl is null || AuthToken is null) return;
        try
        {
            User = await new AuthClient(ServerUrl).MeAsync(AuthToken).ConfigureAwait(true);
            if (User is null) { _tokens.Clear(ServerUrl); AuthToken = null; }
        }
        catch { /* 네트워크 문제: 토큰은 남겨 두고 다음에 다시 */ }
    }

    public async Task LoginAsync(Action<string> openBrowser)
    {
        if (ServerUrl is null || LoggingIn) return;
        LoggingIn = true; Notify();
        _loginCts?.Cancel();
        var cts = _loginCts = new CancellationTokenSource();
        var server = ServerUrl;
        try
        {
            var auth = new AuthClient(server);
            var start = await auth.StartAsync(cts.Token).ConfigureAwait(true);
            openBrowser(start.LoginUrl);
            var result = await auth.WaitForApprovalAsync(start.LoginId, TimeSpan.FromSeconds(start.ExpiresInSeconds > 0 ? start.ExpiresInSeconds : 300), ct: cts.Token).ConfigureAwait(true);
            if (server != ServerUrl) return;
            if (result is AuthClient.LoginPoll.Approved ok)
            {
                AuthToken = ok.Token; User = ok.User;
                _tokens.Save(server, ok.Token);
                Toast($"{ok.User.Nickname}님으로 로그인했어요");
            }
            else Toast("로그인 시간이 끝났어요. 다시 눌러 주세요.");
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Toast("로그인할 수 없어요: " + e.Message); }
        finally { if (_loginCts == cts) { LoggingIn = false; Notify(); } }
    }

    public void CancelLogin() { _loginCts?.Cancel(); LoggingIn = false; Notify(); }

    public async Task LogoutAsync()
    {
        if (ServerUrl is null) return;
        var token = AuthToken;
        _tokens.Clear(ServerUrl); AuthToken = null; User = null; Notify();
        if (token is not null) await new AuthClient(ServerUrl).LogoutAsync(token).ConfigureAwait(true);
    }

    /// 이 서버에서 방을 만들거나 게임에 들어가려면 로그인이 필요한가
    public bool NeedsLogin => Info?.AuthMode == "gl" && User is null;

    // ---- 방 ----

    public async Task JoinAsync(string code, string level = "", bool spectate = false)
    {
        if (ServerUrl is null) return;
        code = code.Trim().ToUpperInvariant();
        if (code.Length != 4) { Toast("방 코드는 4자리예요."); return; }
        LeaveRoom();
        Status = ConnStatus.Connecting; Message = null; Notify();
        RoomInfo? info = null;
        try { info = await new ApiClient(ServerUrl, AuthToken).RoomAsync(code).ConfigureAwait(true); }
        catch { info = new RoomInfo(code, "", 0, true); } // 서버에 닿지 못한 것일 수 있어서 일단 접속을 시도한다
        if (info is null) { Status = ConnStatus.Idle; Toast(ErrorCodes.Describe("room_not_found")); return; }
        SaveSetting("name", PlayerName);
        Rounds.Clear();
        Conn.Start(ServerUrl, code, DisplayName, AuthToken, spectate: spectate, level: level);
        Notify();
    }

    public async Task CreateRoomAsync(bool mobius)
    {
        if (ServerUrl is null || Busy) return;
        Busy = true; Notify();
        try
        {
            var code = await new ApiClient(ServerUrl, AuthToken).CreateRoomAsync(false, mobius).ConfigureAwait(true);
            Busy = false;
            await JoinAsync(code).ConfigureAwait(true);
        }
        catch (UnauthorizedException) { Toast("방을 만들려면 로그인이 필요해요."); }
        catch (Exception e) { Toast("방을 만들 수 없어요: " + e.Message); }
        finally { Busy = false; Notify(); }
    }

    public async Task QuickMatchAsync()
    {
        if (ServerUrl is null || _quickTicket is not null) return;
        var api = new ApiClient(ServerUrl, AuthToken);
        _quickCts = new CancellationTokenSource();
        var ct = _quickCts.Token;
        QuickText = "상대를 찾는 중…"; Notify();
        try
        {
            var t = await api.MatchJoinAsync(DisplayName, ct).ConfigureAwait(true);
            _quickTicket = t.Ticket;
            while (t.Code is null && !ct.IsCancellationRequested)
            {
                QuickText = t.Waiting is > 0 ? $"상대를 찾는 중… (기다리는 사람 {t.Waiting}명)" : "상대를 찾는 중…";
                Notify();
                await Task.Delay(1500, ct).ConfigureAwait(true);
                var polled = await api.MatchPollAsync(_quickTicket, ct).ConfigureAwait(true);
                if (polled is null) { Toast("줄에서 나왔어요. 다시 눌러 주세요."); return; }
                t = polled;
            }
            if (t.Code is not null) { _quickTicket = null; QuickText = ""; await JoinAsync(t.Code).ConfigureAwait(true); }
        }
        catch (OperationCanceledException) { }
        catch (UnauthorizedException) { Toast("빠른 대전은 로그인이 필요해요."); }
        catch (Exception e) { Toast("빠른 대전을 시작할 수 없어요: " + e.Message); }
        finally
        {
            if (_quickTicket is not null) { var tk = _quickTicket; _quickTicket = null; await api.MatchCancelAsync(tk).ConfigureAwait(true); }
            QuickText = ""; Notify();
        }
    }

    public void CancelQuick() { _quickCts?.Cancel(); }
    public bool Queueing => _quickTicket is not null || QuickText.Length > 0;

    public void LeaveRoom()
    {
        Conn.Stop();
        Room = null; MyId = null; Status = ConnStatus.Idle; SelUid = null; SelWeapon = null; CombineFirst = null;
        Notify();
    }

    // ---- 서버 이벤트 ----

    private void OnNet(NetEvent e)
    {
        switch (e)
        {
            case NetEvent.Connected c:
                MyId = c.PlayerId; Observe(c.Room); Status = ConnStatus.Connected; Notify();
                break;
            case NetEvent.State s:
                Observe(s.Room); Notify();
                break;
            case NetEvent.Error err:
                if (err.Code == "room_closed") { LeaveRoom(); Toast(ErrorCodes.Describe(err.Code)); }
                else if (ErrorCodes.Fatal.Contains(err.Code) && Room is null) { Status = ConnStatus.Idle; Toast(ErrorCodes.Describe(err.Code, err.Message)); }
                else Toast(ErrorCodes.Describe(err.Code, err.Message));
                break;
            case NetEvent.Reconnecting:
                Status = ConnStatus.Reconnecting; Notify();
                break;
            case NetEvent.Disconnected d:
                if (Room is not null || Status != ConnStatus.Idle)
                {
                    var wasIn = Room is not null;
                    Room = null; MyId = null; Status = ConnStatus.Idle;
                    if (d.Reason == "gave_up") Toast("연결이 끊겼어요. 다시 들어와 주세요.");
                    else if (wasIn && d.Reason != "stopped") Toast("연결이 끊겼어요.");
                    Notify();
                }
                break;
        }
    }

    private void Observe(RoomSnapshot room)
    {
        var prev = Room;
        if (prev?.Chess?.Round != room.Chess?.Round)
        {
            foreach (var ev in room.Chess?.Me?.Evolved ?? Array.Empty<ChessEvolved>())
                Toast($"{Unit(ev.From)?.NameKo ?? ev.From}이(가) {Unit(ev.To)?.NameKo ?? ev.To}(으)로 진화했어요!");
        }
        if (prev?.Phase == "lobby" && room.Phase == "prep") Rounds.Clear();
        if (room.Phase == "combat" && room.Chess?.Combat is { } cb) Rounds[room.Chess.Round] = cb;
        if (prev?.Phase != room.Phase || prev?.Chess?.Round != room.Chess?.Round) { SelUid = null; SelWeapon = null; CombineFirst = null; }
        Room = room;
    }

    // ---- 행동 ----
    public void Ready(bool ready) => _ = Conn.ReadyAsync(ready);
    public void Buy(int slot) => _ = Conn.BuyAsync(slot);
    public void Sell(string uid) { SelUid = null; _ = Conn.SellAsync(uid); Notify(); }
    public void Reroll() => _ = Conn.RerollAsync();
    public void Deploy(string uid, int col, int row) { SelUid = null; _ = Conn.DeployAsync(uid, col, row); Notify(); }
    public void Bench(string uid) { SelUid = null; _ = Conn.BenchAsync(uid); Notify(); }
    public void Done() { SelUid = null; _ = Conn.DoneAsync(); Notify(); }
    public void Surrender() => _ = Conn.SurrenderAsync();
    public void Market(int slot) => _ = Conn.MarketAsync(slot);
    public void Smelt(string material) => _ = Conn.SmeltAsync(material);
    public void Combine(ChessItem a, ChessItem b) { CombineFirst = null; _ = Conn.CombineAsync(a, b); Notify(); }
    public void Equip(string weaponId, string uid) { SelWeapon = null; _ = Conn.EquipAsync(weaponId, uid); Notify(); }
    public void Unequip(string uid) => _ = Conn.UnequipAsync(uid);
    public void Gene(string uid, string to) { _ = Conn.GeneAsync(uid, to); }

    /// 대기석의 기물을 알아서 판에 놓는다. 단단한 역할은 앞줄, 약한 역할은 뒷줄, 가운데 칸부터.
    public void AutoPlace()
    {
        var me = Chess?.Me;
        if (me is null || Chess is null) return;
        var taken = me.Board.Where(u => u.Col is not null && u.Row is not null).Select(u => u.Row!.Value * 8 + u.Col!.Value).ToHashSet();
        var free = Chess.DeployCap - me.Board.Length;
        int[] cols = { 3, 4, 2, 5, 1, 6, 0, 7 };
        int PrefRow(ChessUnitView u) => Unit(u.DefId)?.Role switch { "탱커" => 0, "지휘" => 1, "암살" => 1, "기동" => 1, "제어" => 2, "딜러" => 2, _ => 3 };
        SelUid = null;
        foreach (var unit in me.Bench.Where(b => b is not null).Select(b => b!).OrderBy(PrefRow))
        {
            if (free <= 0) break;
            var first = PrefRow(unit);
            var rows = new[] { first }.Concat(new[] { 0, 1, 2, 3 }.Where(r => r != first));
            var placed = false;
            foreach (var row in rows)
            {
                foreach (var col in cols)
                {
                    if (taken.Contains(row * 8 + col)) continue;
                    taken.Add(row * 8 + col);
                    _ = Conn.DeployAsync(unit.Uid, col, row);
                    placed = true; break;
                }
                if (placed) break;
            }
            if (placed) free--;
        }
    }

    // ---- 시간 ----
    /// 화면 확인용(--smoke): 전투 재생 위치를 정해 둔다
    public double? DemoPosition { get; set; }
    public long? DemoRemainingMs { get; set; }
    public long? RemainingMs() => DemoRemainingMs ?? Conn.RemainingMs();

    /// 화면 확인용(--smoke): 서버에 붙지 않고 저장해 둔 방 상태로 화면을 띄운다
    public void LoadDemo(ChessCatalog catalog, RoomSnapshot room, string playerId)
    {
        ServerUrl = "http://demo.local"; ServerName = "데모 서버";
        Info = new ServerInfo(1, "데모 서버", "local", "open", "vanilla", "0.2.0", "official", Array.Empty<ServerPack>(), true, false);
        Catalog = catalog; Room = room; MyId = playerId; Status = ConnStatus.Connected;
        if (room.Phase == "combat" && room.Chess?.Combat is { } cb) Rounds[room.Chess.Round] = cb;
        Notify();
    }

    public void LoadDemoServerOnly(ChessCatalog catalog)
    {
        ServerUrl = "http://demo.local"; ServerName = "데모 서버";
        Info = new ServerInfo(1, "데모 서버", "local", "open", "vanilla", "0.2.0", "official", Array.Empty<ServerPack>(), true, false);
        Catalog = catalog; Status = ConnStatus.Idle;
        Notify();
    }

    /// 전투 재생 위치(박자, 소수). 서버가 정한 전투 단계 시간 안에서 흐른다.
    public double PlaybackPosition(ChessCombatSnapshot combat)
    {
        if (DemoPosition is { } demo) return Math.Min(Math.Max(demo, 0), combat.Beats);
        var room = Room;
        if (room?.PhaseEndsAt is not { } end || RemainingMs() is not { } remaining) return 0;
        var duration = (double)(end - room.PhaseStartedAt);
        var beatMs = duration / (combat.Beats + 3);
        if (beatMs <= 0) return 0;
        var elapsed = duration - remaining;
        return Math.Min(Math.Max(elapsed / beatMs - 1, 0), combat.Beats);
    }
}

/// Commander.Core 의 ServerUrl 클래스와 이 파일의 속성 이름(ServerUrl)이 겹치지 않게 부르는 이름
internal static class ServerUrl_
{
    public static string? Normalize(string? text) => Commander.Core.ServerUrl.Normalize(text);
}
