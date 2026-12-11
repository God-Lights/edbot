using Commander.Core;
using Xunit;
using Xunit.Abstractions;

/// 로컬 서버(이름만으로 들어가는 서버)가 떠 있을 때만 도는 통합 시험. COMMANDER_TEST_SERVER=http://127.0.0.1:8806
/// 서버의 봇 방(ADMN)은 한 번 쓰면 비워질 때까지 남으므로, 다시 돌리려면 서버를 새로 켠다.
public class BotMatchTests
{
    private readonly ITestOutputHelper _out;
    public BotMatchTests(ITestOutputHelper output) => _out = output;

    private static string? Server => Environment.GetEnvironmentVariable("COMMANDER_TEST_SERVER");

    [Fact]
    public async Task ServerInfoAndCatalog()
    {
        if (Server is null) return;
        var api = new ApiClient(Server);
        var info = await api.ServerInfoAsync();
        Assert.NotNull(info);
        Assert.True(info!.IsCompatible);
        var catalog = await api.ChessCatalogAsync();
        Assert.True(catalog.Units.Length >= 20);
        Assert.Null(await api.RoomAsync("ZZZZ"));
    }

    [Fact]
    public async Task PlaysABotMatchUntilCombatAndSurrender()
    {
        if (Server is null) return;
        var events = new System.Collections.Concurrent.ConcurrentQueue<NetEvent>();
        await using var conn = new RoomConnection();
        conn.Event += events.Enqueue;
        conn.Start(Server, "ADMN", "시험봇", null, level: "easy");

        RoomSnapshot? Latest() => conn.Room;
        async Task<RoomSnapshot> WaitFor(Func<RoomSnapshot, bool> cond, int seconds, string what)
        {
            var end = DateTime.UtcNow.AddSeconds(seconds);
            while (DateTime.UtcNow < end)
            {
                var r = Latest();
                if (r is not null && cond(r)) return r;
                await Task.Delay(100);
            }
            var last = Latest();
            throw new Xunit.Sdk.XunitException($"시간 초과: {what} (phase={last?.Phase}) 이벤트: {string.Join(" | ", events)}");
        }

        var room = await WaitFor(r => true, 10, "welcome");
        Assert.NotNull(conn.PlayerId);
        _out.WriteLine($"연결됨 phase={room.Phase} players={room.Players.Length}");
        Assert.Contains(events, e => e is NetEvent.Connected);

        if (room.Phase == "lobby") { Assert.True(await conn.ReadyAsync(true)); }
        room = await WaitFor(r => r.Phase == "prep" && r.Chess?.Me is not null, 30, "prep");
        var chess = room.Chess!;
        Assert.Equal(5, chess.Me!.Shop.Length);
        _out.WriteLine($"prep round={chess.Round} gold={chess.Me.Gold}");

        // 사서 판에 올리고 준비 끝
        Assert.True(await conn.BuyAsync(0));
        room = await WaitFor(r => r.Chess!.Me!.Bench.Any(b => b is not null) || r.Chess.Me.Board.Length > 0, 10, "산 기물");
        var bench = room.Chess!.Me!.Bench.FirstOrDefault(b => b is not null);
        if (bench is not null)
        {
            Assert.True(await conn.DeployAsync(bench.Uid, 3, 0));
            room = await WaitFor(r => r.Chess!.Me!.Board.Any(u => u.Uid == bench.Uid && u.Col == 3 && u.Row == 0), 10, "배치");
        }
        Assert.True(await conn.DoneAsync());

        room = await WaitFor(r => r.Phase == "combat" && r.Chess?.Combat is not null, 60, "combat");
        var combat = room.Chess!.Combat!;
        Assert.True(combat.Units.Length >= 1);
        Assert.True(combat.Frames.Length > 1);
        _out.WriteLine($"combat beats={combat.Beats} units={combat.Units.Length} events={combat.Events.Length}");
        Assert.NotNull(conn.RemainingMs());

        Assert.True(await conn.SurrenderAsync());
        room = await WaitFor(r => r.Phase == "result", 30, "result");
        Assert.NotNull(room.Result);
        Assert.Equal(1, room.Result!.Winner); // 항복했으니 봇(seat 1)이 이긴다
        _out.WriteLine($"result winner={room.Result.Winner} reason={room.Result.Reason}");
    }
}
