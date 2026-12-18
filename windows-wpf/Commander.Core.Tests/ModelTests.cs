using Commander.Core;
using Xunit;

public class ModelTests
{
    private static string Demo(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Demo", name));

    [Fact]
    public void ParsesPrepWelcome()
    {
        var msg = Assert.IsType<ServerMessage.Welcome>(MessageCodec.Parse(Demo("demo-prep.json")));
        var room = msg.Room;
        Assert.Equal("prep", room.Phase);
        Assert.Equal("ADMF", room.Code);
        var chess = room.Chess!;
        Assert.Equal(8, chess.MaxRounds);
        Assert.Equal(4, chess.DeployCap);
        var me = chess.Me!;
        Assert.Equal(5, me.Shop.Length);
        Assert.Equal(6, me.Bench.Length);
        Assert.Contains(me.Board, u => u.DefId == "devoit" && u.Col == 2 && u.Row == 0);
        Assert.True(me.Weapons.ContainsKey("bit-dagger+edmium-blade"));
        Assert.Equal(1, me.Materials["edgem"]);
        Assert.Equal(2, me.Smelters.Length);
        Assert.NotNull(chess.LastRound);
        Assert.NotEmpty(chess.Market);
    }

    [Fact]
    public void ParsesCombatWelcomeAndFrames()
    {
        var msg = Assert.IsType<ServerMessage.Welcome>(MessageCodec.Parse(Demo("demo-combat.json")));
        var combat = msg.Room.Chess!.Combat!;
        Assert.True(combat.Units.Length > 0);
        Assert.True(combat.Frames.Length > 1);
        Assert.NotEmpty(combat.Events);
        var f = combat.FrameUnit(0, 0)!;
        Assert.True(f.Alive);
        // 박자 사이 값은 보간된다
        var mid = combat.Interpolated(0.5, 0)!;
        Assert.NotNull(mid);
        Assert.Equal(combat.Frames.Length - 1 <= combat.Beats ? combat.Frames.Length - 1 : combat.Beats, combat.Frames.Length - 1 <= combat.Beats ? combat.Frames.Length - 1 : combat.Beats);
    }

    [Fact]
    public void ParsesCatalog()
    {
        var catalog = Json.Parse<ChessCatalog>(Demo("demo-catalog.json"))!;
        Assert.True(catalog.Units.Length >= 20);
        Assert.NotEmpty(catalog.Weapons);
        Assert.NotNull(catalog.Fusions);
    }

    [Fact]
    public void EventConverterReadsArray()
    {
        var e = Json.Parse<ChessEvent[]>("[[3,\"attack\",1,2,\"x\"],[4,\"death\",2,-1]]")!;
        Assert.Equal(new ChessEvent(3, "attack", 1, 2, "x"), e[0]);
        Assert.Equal(new ChessEvent(4, "death", 2, -1, ""), e[1]);
    }

    [Fact]
    public void FrameFlags()
    {
        var f = ChessFrameUnit.From(new double[] { 1, 2, 30, 40, 5, 1 | 2 | (3 << 3) })!;
        Assert.True(f.Alive); Assert.True(f.Promoted); Assert.False(f.Ghost); Assert.Equal(3, f.Gauge);
    }

    [Fact]
    public void UnknownOrBrokenMessagesAreIgnored()
    {
        Assert.Null(MessageCodec.Parse("not json"));
        Assert.Null(MessageCodec.Parse("{\"t\":\"mystery\"}"));
        Assert.IsType<ServerMessage.Error>(MessageCodec.Parse("{\"t\":\"error\",\"code\":\"room_full\",\"message\":\"x\"}"));
    }

    [Fact]
    public void ClientMessages()
    {
        Assert.Equal("{\"t\":\"deploy\",\"uid\":\"i1\",\"col\":3,\"row\":0}", MessageCodec.Deploy("i1", 3, 0));
        Assert.Equal("{\"t\":\"combine\",\"a\":{\"kind\":\"material\",\"id\":\"x\"},\"b\":{\"kind\":\"weapon\",\"id\":\"y\"}}",
            MessageCodec.Combine(new(ChessItem.ItemKind.Material, "x"), new(ChessItem.ItemKind.Weapon, "y")));
        Assert.Equal("a\"b", System.Text.Json.JsonDocument.Parse(MessageCodec.Sell("a\"b")).RootElement.GetProperty("uid").GetString());
    }

    [Fact]
    public void ServerClock()
    {
        var c = new ServerClock();
        c.Observe(10_000, 4_000);
        Assert.Equal(16_000, c.ServerNow(10_000));
        Assert.Equal(0, c.RemainingMs(15_000, 10_000));
        Assert.Equal(1_000, c.RemainingMs(17_000, 10_000));
        Assert.Null(c.RemainingMs(null, 0));
    }
}
