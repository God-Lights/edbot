using System.Text.Json;
using System.Text.Json.Serialization;

namespace Commander.Core;

// 서버(server/src/protocol.ts)와 주고받는 메시지 형식. iOS 앱의 EdbotKit 과 같은 모양이다.
// 모르는 필드는 무시하고, 없는 필드는 null 이다 (오래된 서버와도 맞게).

public static class Json
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };

    public static T? Parse<T>(string json)
    {
        try { return JsonSerializer.Deserialize<T>(json, Options); }
        catch (JsonException) { return default; }
    }
}

public sealed record PublicPlayer(string Id, string Name, int Seat, bool Connected, bool Ready);

public sealed record ChessEvo(double Engine, double Core);

public sealed record ChessUnitView(string Uid, string DefId, int Star, int? Col, int? Row, string? Weapon, ChessEvo? Evo);

public sealed record ChessEvolved(string Uid, string From, string To);

public sealed record ChessSelfSnapshot(
    int Hp, int Gold, string?[] Shop, ChessUnitView?[] Bench, ChessUnitView[] Board, bool Done, int RerollCost, int NextIncome,
    string[] Synergies, Dictionary<string, int> Materials, Dictionary<string, int> Weapons, string?[] Smelters, bool MarketBought,
    ChessEvolved[]? Evolved);

public sealed record ChessMarketItem(string Material, int Price);

public sealed record ChessTileView(int X, int Y, string Material);

public sealed record ChessOpponentSnapshot(int Hp, bool Done, int BoardCount);

public sealed record ChessCombatPlacement(string DefId, int Star, int Col, int Row);

public sealed record ChessCombatUnit(string DefId, int Seat, int Star, double MaxHp, bool Summon, string? Weapon, string? PromotedTo, double? PromotedMaxHp)
{
    public (string DefId, double MaxHp) Form(bool promoted) => promoted && PromotedTo is not null ? (PromotedTo, PromotedMaxHp ?? MaxHp) : (DefId, MaxHp);
}

/// 전투 중 일어난 일 하나: [박자, 종류, 행동한 기물 번호, 대상 번호(-1 없음), 능력 id]
[JsonConverter(typeof(ChessEventConverter))]
public sealed record ChessEvent(int Beat, string Kind, int Unit, int Target, string Text);

public sealed class ChessEventConverter : JsonConverter<ChessEvent>
{
    public override ChessEvent Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("event must be an array");
        reader.Read(); var beat = reader.GetInt32();
        reader.Read(); var kind = reader.GetString() ?? "";
        reader.Read(); var unit = reader.GetInt32();
        reader.Read(); var target = reader.GetInt32();
        var text = "";
        reader.Read();
        if (reader.TokenType == JsonTokenType.String) { text = reader.GetString() ?? ""; reader.Read(); }
        while (reader.TokenType != JsonTokenType.EndArray) reader.Read();
        return new ChessEvent(beat, kind, unit, target, text);
    }

    public override void Write(Utf8JsonWriter writer, ChessEvent value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        writer.WriteNumberValue(value.Beat); writer.WriteStringValue(value.Kind); writer.WriteNumberValue(value.Unit);
        writer.WriteNumberValue(value.Target); writer.WriteStringValue(value.Text);
        writer.WriteEndArray();
    }
}

/// 한 기물의 한 박자 모습. 서버는 [x, y, hp, energy, shield, flags] 배열로 보낸다.
/// flags: 1=생존, 2=승급, 4=밑면(유령), 8 이상=웜홀 게이지(flags >> 3).
public sealed record ChessFrameUnit(double X, double Y, double Hp, double Energy, double Shield, bool Alive, bool Promoted, bool Ghost, int Gauge, double Fade)
{
    public static ChessFrameUnit? From(double[]? v)
    {
        if (v is null || v.Length < 6) return null;
        var flags = (int)v[5];
        return new ChessFrameUnit(v[0], v[1], v[2], v[3], v[4], (flags & 1) != 0, (flags & 2) != 0, (flags & 4) != 0, flags >> 3, 1);
    }
}

public sealed record ChessCombatSnapshot(
    ChessCombatPlacement[][] Boards, ChessCombatUnit[] Units, double[][][] Frames, ChessEvent[] Events, int? Winner, int[] Survivors,
    int[] Damage, int Beats, ChessTileView[] Tiles, int[][] Mines, int[] GoldBonus, bool? Mobius)
{
    /// 돌발 사망이 시작되는 박자 (서버 sim.ts 와 같게)
    public int SuddenDeathBeat => Mobius == true ? 28 : 20;

    public ChessFrameUnit? FrameUnit(int beat, int index)
    {
        if (beat < 0 || beat >= Frames.Length || index < 0 || index >= Frames[beat].Length) return null;
        return ChessFrameUnit.From(Frames[beat][index]);
    }

    /// 박자 위치(소수)에서 기물 i 의 모습. 두 박자 사이는 위치만 부드럽게 잇는다.
    public ChessFrameUnit? Interpolated(double position, int index)
    {
        var last = Math.Max(0, Frames.Length - 1);
        var clamped = Math.Min(Math.Max(position, 0), last);
        var k = Math.Min((int)Math.Floor(clamped), last);
        var a = FrameUnit(k, index);
        if (a is null) return null;
        if (k >= last) return a;
        var b = FrameUnit(k + 1, index);
        if (b is null || !a.Alive || !b.Alive) return a;
        var t = clamped - k;
        // 이음매를 넘는 박자: 미끄러지지 않고 그 자리에서 사라졌다가 반대편에서 나타난다.
        if (a.Ghost != b.Ghost && (Math.Abs(a.X - b.X) > 1.5 || Math.Abs(a.Y - b.Y) > 1.5))
            return t < 0.5 ? a with { Fade = 1 - 2 * t } : b with { Fade = 2 * t - 1 };
        var to = t < 0.5 ? a : b;
        return new ChessFrameUnit(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t, a.Hp + (b.Hp - a.Hp) * t,
            a.Energy + (b.Energy - a.Energy) * t, a.Shield + (b.Shield - a.Shield) * t, true, b.Promoted, to.Ghost, to.Gauge, 1);
    }

    /// 박자 beat 까지(그 박자 포함) 캐진 칸 번호
    public HashSet<int> MinedTiles(int beat) =>
        Mines.Where(m => m.Length >= 2 && m[0] <= beat).Select(m => m[1]).ToHashSet();
}

public sealed record ChessRoundSummary(int Round, int? Winner, int[] Damage, int[] Survivors);

public sealed record ChessRoundResult(int Round, int? Winner, int? Deathmatch);

public sealed record ChessSnapshot(
    int Round, int MaxRounds, int? StartHp, int DeployCap, int[] ShopOdds, ChessTileView[] Tiles, ChessMarketItem[] Market, bool? Lite,
    int[]? Hps, ChessSelfSnapshot? Me, ChessOpponentSnapshot? Opponent, ChessCombatSnapshot? Combat, ChessRoundSummary? LastRound,
    int[] RoundWins, int? WinTarget, int? Deathmatch, int? DeathmatchGold, ChessRoundResult[]? RoundResults);

public sealed record RatingChange(int Before, int After)
{
    public int Delta => After - Before;
}

public sealed record ResultSnapshot(RatingChange?[] Ratings, int? Winner, string Reason, int[] Score, int[] Kills);

public sealed record RoomSnapshot(
    bool? IsHost, string Code, string Phase, long PhaseStartedAt, long? PhaseEndsAt, long ServerTime, PublicPlayer[] Players,
    ChessSnapshot? Chess, ResultSnapshot? Result, bool? Mobius)
{
    public PublicPlayer? Player(string? id) => id is null ? null : Players.FirstOrDefault(p => p.Id == id);
}

public sealed record RoomInfo(string Code, string Phase, int Players, bool Joinable);

// ---- 도감 (GET /api/chess) ----

public sealed record ChessUnitInfo(string Id, string NameKo, string Piece, string Faction, int Cost, string Role, int Hp, int Atk, string AbilityText, bool Passive);

public sealed record ChessSynergyInfo(string Id, string Piece, int Need, int Tier, string NameKo, string Text);

public sealed record ChessMaterialInfo(string Id, string NameKo, string Rarity, string WeaponId, int? Price);

public sealed record ChessWeaponInfo(string Id, string NameKo, string MaterialId, string Rarity, string Text);

public sealed record ChessFusion(string A, string B, string Result);

public sealed record ChessTraitInfo(string Id, string NameKo, int Need, int Tier, string Text, string[] Members);

public sealed record ChessGeneRule(string From, ChessGeneOption[] Options);

public sealed record ChessGeneOption(string To, string Gen, string Grade, int MinRound);

public sealed record ChessCatalog(
    ChessUnitInfo[] Units, ChessSynergyInfo[] Synergies, ChessMaterialInfo[] Materials, ChessWeaponInfo[] Weapons,
    ChessFusion[]? Fusions, string? Ruleset, ChessTraitInfo[]? Traits, ChessGeneRule? Genes);

// ---- 서버 정보, 로그인, 랭킹 ----

public sealed record ServerPack(string Id, string Name, string Version, string? Kind);

public sealed record ServerInfo(
    [property: JsonPropertyName("protocol")] int Protocol, string Name, string Env, string AuthMode, string? Edition, string? Version,
    string? Ruleset, ServerPack[]? Packs, bool? Ranking, bool? GuestRooms)
{
    public const int ClientProtocol = 1;
    /// 앱이 이 서버를 이해할 수 있는가 (서버의 메시지 형식이 앱보다 새로우면 false)
    public bool IsCompatible => Protocol <= ClientProtocol;
}

public sealed record AuthUser(string Id, string Username, string Nickname, bool EmailVerified);

public sealed record LoginStart(string LoginId, string LoginUrl, int ExpiresInSeconds);

public sealed record LeaderboardEntry(int Rank, string Nickname, int Rating, int Games, int Wins, int Losses, int Draws, bool IsMe);

public sealed record PlayerStats(string Nickname, int Rating, int Rank, int Games, int Wins, int Losses, int Draws);

public sealed record MatchTicket(string Ticket, string Status, string? Code, int? Waiting);

/// 서버가 보내는 메시지 (welcome, state, pong, error)
public abstract record ServerMessage
{
    public sealed record Welcome(string PlayerId, string Token, RoomSnapshot Room) : ServerMessage;
    public sealed record State(RoomSnapshot Room) : ServerMessage;
    public sealed record Pong(long Ts, long ServerTime) : ServerMessage;
    public sealed record Error(string Code, string Message) : ServerMessage;
}

public static class MessageCodec
{
    private sealed record Raw(string T, string? PlayerId, string? Token, RoomSnapshot? Room, long? Ts, long? ServerTime, string? Code, string? Message);

    /// 서버가 보낸 JSON 을 해석한다. 형식이 틀리거나 모르는 메시지면 null (메시지 하나 때문에 연결이 끊기면 안 된다).
    public static ServerMessage? Parse(string json)
    {
        var raw = Json.Parse<Raw>(json);
        if (raw is null) return null;
        return raw.T switch
        {
            "welcome" when raw.PlayerId is not null && raw.Token is not null && raw.Room is not null => new ServerMessage.Welcome(raw.PlayerId, raw.Token, raw.Room),
            "state" when raw.Room is not null => new ServerMessage.State(raw.Room),
            "pong" when raw.Ts is not null && raw.ServerTime is not null => new ServerMessage.Pong(raw.Ts.Value, raw.ServerTime.Value),
            "error" when raw.Code is not null => new ServerMessage.Error(raw.Code, raw.Message ?? ""),
            _ => null,
        };
    }

    private static string Q(string s) => JsonSerializer.Serialize(s);

    public static string Ready(bool ready) => $"{{\"t\":\"ready\",\"ready\":{(ready ? "true" : "false")}}}";
    public static string Buy(int slot) => $"{{\"t\":\"buy\",\"slot\":{slot}}}";
    public static string Sell(string uid) => $"{{\"t\":\"sell\",\"uid\":{Q(uid)}}}";
    public static string Reroll() => "{\"t\":\"reroll\"}";
    public static string Deploy(string uid, int col, int row) => $"{{\"t\":\"deploy\",\"uid\":{Q(uid)},\"col\":{col},\"row\":{row}}}";
    public static string Bench(string uid) => $"{{\"t\":\"bench\",\"uid\":{Q(uid)}}}";
    public static string Market(int slot) => $"{{\"t\":\"market\",\"slot\":{slot}}}";
    public static string Smelt(string material) => $"{{\"t\":\"smelt\",\"material\":{Q(material)}}}";
    public static string Equip(string weaponId, string uid) => $"{{\"t\":\"equip\",\"weaponId\":{Q(weaponId)},\"uid\":{Q(uid)}}}";
    public static string Unequip(string uid) => $"{{\"t\":\"unequip\",\"uid\":{Q(uid)}}}";
    public static string Combine(ChessItem a, ChessItem b) =>
        $"{{\"t\":\"combine\",\"a\":{{\"kind\":\"{a.Kind.ToString().ToLowerInvariant()}\",\"id\":{Q(a.Id)}}},\"b\":{{\"kind\":\"{b.Kind.ToString().ToLowerInvariant()}\",\"id\":{Q(b.Id)}}}}}";
    public static string Gene(string uid, string to) => $"{{\"t\":\"gene\",\"uid\":{Q(uid)},\"to\":{Q(to)}}}";
    public static string Done() => "{\"t\":\"done\"}";
    public static string Surrender() => "{\"t\":\"surrender\"}";
    public static string Ping(long ts) => $"{{\"t\":\"ping\",\"ts\":{ts}}}";
}
