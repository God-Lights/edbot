using Commander.Core;
using Xunit;

public class LogicTests
{
    [Theory]
    [InlineData("127.0.0.1:8806", "http://127.0.0.1:8806")]
    [InlineData("192.168.0.5:8787/", "http://192.168.0.5:8787")]
    [InlineData("localhost:3000", "http://localhost:3000")]
    [InlineData("edgame-api.officialgl.com", "https://edgame-api.officialgl.com")]
    [InlineData("https://example.com/", "https://example.com")]
    [InlineData("http://10.0.0.2:1", "http://10.0.0.2:1")]
    public void NormalizesServerUrls(string input, string expected) => Assert.Equal(expected, ServerUrl.Normalize(input));

    [Theory]
    [InlineData("")]
    [InlineData("ftp://x.com")]
    [InlineData("   ")]
    public void RejectsBadServerUrls(string input) => Assert.Null(ServerUrl.Normalize(input));

    [Fact]
    public void WebSocketBase()
    {
        Assert.Equal("wss://a.com", ServerUrl.WebSocketBase("https://a.com"));
        Assert.Equal("ws://1.2.3.4:5", ServerUrl.WebSocketBase("http://1.2.3.4:5"));
    }

    [Fact]
    public void ParsesConnectLink()
    {
        var l = ConnectLink.Parse("commander://connect?url=http%3A%2F%2F192.168.0.5%3A8787&name=%EB%82%B4%EC%84%9C%EB%B2%84")!;
        Assert.Equal("http://192.168.0.5:8787", l.ServerUrl);
        Assert.Equal("내서버", l.Name);
        Assert.Null(ConnectLink.Parse("commander://other?url=x"));
        Assert.Null(ConnectLink.Parse("https://connect?url=x"));
        Assert.Null(ConnectLink.Parse("commander://connect?url=ftp%3A%2F%2Fx"));
        Assert.Equal("commander://connect?url=a", ConnectLink.FindInArgs(new[] { "x", "commander://connect?url=a" }));
    }

    [Fact]
    public void FoundServerFromTxt()
    {
        var f = FoundServer.FromTxt(new Dictionary<string, string> { ["name"] = "방", ["ip"] = "192.168.0.7,10.0.0.1", ["port"] = "8787", ["ed"] = "expert" }, "x")!;
        Assert.Equal("http://192.168.0.7:8787", f.Url);
        Assert.True(f.Expert);
        Assert.Null(FoundServer.FromTxt(new Dictionary<string, string> { ["ip"] = "a.b", ["port"] = "1" }, "x"));
        Assert.Null(FoundServer.FromTxt(new Dictionary<string, string> { ["ip"] = "1.2.3.4", ["port"] = "99999" }, "x"));
        Assert.Equal("http://[fe80::1]:9", FoundServer.FromTxt(new Dictionary<string, string> { ["ip"] = "fe80::1", ["port"] = "9" }, "n")!.Url);
    }

    [Fact]
    public void VersionsAndUpdate()
    {
        Assert.True(Versions.IsNewer("0.2.0", "0.1.9"));
        Assert.False(Versions.IsNewer("0.1.0", "0.1.0"));
        Assert.True(Versions.IsRelease("0.2.0"));
        Assert.False(Versions.IsRelease("0.0.12"));
        var json = """
        [{"tag_name":"windows-v0.3.0","draft":false,"prerelease":false,"assets":[{"name":"COMMANDER-Setup-0.3.0.exe","browser_download_url":"https://x/3"}]},
         {"tag_name":"windows-v0.9.0","draft":false,"prerelease":true,"assets":[{"name":"COMMANDER-Setup-0.9.0.exe","browser_download_url":"https://x/9"}]},
         {"tag_name":"android-v5.0.0","draft":false,"prerelease":false,"assets":[]}]
        """;
        Assert.Equal("0.3.0", Updater.Pick(json, "0.2.0")!.Version);
        Assert.Null(Updater.Pick(json, "0.3.0"));
        Assert.Null(Updater.Pick("garbage", "0.1.0"));
    }

    private static readonly ChessWeaponInfo[] W =
    {
        new("a-sword", "검", "a-ore", "common", "공격"), new("b-shield", "방패", "b-ore", "uncommon", "방어"),
    };
    private static readonly ChessFusion[] F = { new("a-ore", "b-ore", "c-ore") };

    [Fact]
    public void Crafting()
    {
        var m = ChessItem.ItemKind.Material; var w = ChessItem.ItemKind.Weapon;
        Assert.Equal(new ChessItem(m, "c-ore"), Core_Combine(new(m, "b-ore"), new(m, "a-ore")));
        Assert.Null(Core_Combine(new(m, "a-ore"), new(m, "a-ore")));
        Assert.Equal(new ChessItem(w, "a-sword*"), Core_Combine(new(w, "a-sword"), new(w, "a-sword")));
        Assert.Equal(new ChessItem(w, "a-sword+b-shield"), Core_Combine(new(w, "b-shield"), new(w, "a-sword")));
        Assert.Equal(new ChessItem(w, "a-sword*"), Core_Combine(new(w, "a-sword"), new(m, "a-ore")));
        Assert.Null(Core_Combine(new(w, "a-sword"), new(m, "b-ore")));
        Assert.Equal("검 ★2", Commander.Core.Crafting.WeaponInfo("a-sword*", W)!.NameKo);
        Assert.Equal("검 + 방패", Commander.Core.Crafting.WeaponInfo("a-sword+b-shield", W)!.NameKo);
        Assert.Null(Commander.Core.Crafting.WeaponInfo("b-shield+a-sword", W));
        Assert.Equal("uncommon", Commander.Core.Crafting.WeaponInfo("a-sword+b-shield", W)!.Rarity);
    }

    private static ChessItem? Core_Combine(ChessItem a, ChessItem b) => Commander.Core.Crafting.Combine(a, b, W, F);

    [Fact]
    public void RecentServersKeepSixAndSurviveCorruption()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var file = Path.Combine(dir, "r.json");
        var r = new RecentServers(file);
        for (var i = 0; i < 8; i++) r.Remember($"http://h{i}", $"n{i}");
        Assert.Equal(6, r.List().Count);
        Assert.Equal("http://h7", r.List()[0].Url);
        r.Remember("http://h5", null);
        Assert.Equal("http://h5", r.List()[0].Url);
        Assert.Equal("n5", r.List()[0].Name); // 이름은 이전 것을 유지
        r.Forget("http://h5");
        Assert.DoesNotContain(r.List(), s => s.Url == "http://h5");
        File.WriteAllText(file, "{{{");
        Assert.Empty(r.List());
    }

    [Fact]
    public void FileTokenStorePerServerAndProtected()
    {
        var dir = Directory.CreateTempSubdirectory().FullName;
        var file = Path.Combine(dir, "t.bin");
        var s = new FileTokenStore(file, b => b.Select(x => (byte)(x ^ 0x5A)).ToArray(), b => b.Select(x => (byte)(x ^ 0x5A)).ToArray());
        s.Save("http://a", "T1"); s.Save("http://b", "T2");
        Assert.Equal("T1", s.Load("http://a"));
        Assert.DoesNotContain("T1", File.ReadAllText(file));
        s.Clear("http://a");
        Assert.Null(s.Load("http://a"));
        Assert.Equal("T2", s.Load("http://b"));
    }
}
