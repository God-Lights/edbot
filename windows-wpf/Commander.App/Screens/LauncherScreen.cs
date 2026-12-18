using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Commander.Core;

namespace Commander.App.Screens;

/// 첫 화면: 서버 고르기 (공식 서버 · 같은 와이파이 · 최근 서버 · 직접 연결)
public sealed class LauncherScreen : Screen
{
    private readonly Func<IReadOnlyList<FoundServer>> _found;
    private readonly Func<AppUpdate?> _update;
    private readonly Action<string> _openUrl;
    private readonly string _version;
    private TextBox? _manual;
    private TextBlock? _error;

    public LauncherScreen(AppModel model, Func<IReadOnlyList<FoundServer>> found, Func<AppUpdate?> update, Action<string> openUrl, string version) : base(model)
    {
        _found = found; _update = update; _openUrl = openUrl; _version = version;
    }

    private void Open(string url, string? name) => _ = M.SelectServerAsync(url, name);

    public override void Refresh()
    {
        var typed = _manual?.Text ?? "";
        Clear();
        Add(new Image { Source = Ui.Image("logo.png"), Stretch = Stretch.Uniform }, 40, 30, 150, 145);
        Add(Ui.Txt("COMMANDER", 40, Theme.Text, FontWeights.Bold), 210, 52);
        Add(Ui.Txt("체스판 자동 전투 · 서버를 골라 시작해요", 17, Theme.Muted), 214, 112);

        var update = _update();
        if (update is not null)
        {
            var bar = Ui.HStack(12, Ui.Txt($"새 버전 {update.Version} 이(가) 나왔어요", 15, Theme.WarnBrush, FontWeights.Bold), Ui.Btn("받으러 가기", () => _openUrl(update.DownloadUrl), true, 14, 0, 32));
            Add(Ui.Panel(bar, 8, 10, Theme.B("#2B2100"), Theme.WarnBrush), 700, 60);
        }

        var recent = M.Recent.List();
        double x = 40;
        // 왼쪽: 이어하기 + 공식 서버 + 같은 와이파이
        var left = new StackPanel { Width = 560 };
        if (recent.Count > 0)
        {
            var last = recent[0];
            left.Children.Add(Ui.Btn($"이어하기 · {last.Name ?? Short(last.Url)}", () => Open(last.Url, last.Name), true, 18, 560, 54));
        }
        left.Children.Add(Section("공식 서버"));
        left.Children.Add(ServerRow("공식 서버", Short(ServerUrl.Official), () => Open(ServerUrl.Official, "공식 서버"), null));
        left.Children.Add(Section("같은 와이파이"));
        var found = _found();
        if (found.Count == 0) left.Children.Add(Ui.Txt("찾는 중… 서버 앱이 켜져 있는지 확인해 주세요. (Windows 방화벽이 물으면 \"허용\")", 13, Theme.Muted));
        foreach (var f in found) left.Children.Add(ServerRow(f.Name, Short(f.Url) + (f.Expert ? " · 엑스퍼트" : ""), () => Open(f.Url, f.Name), null));
        Add(left, x, 210);

        // 오른쪽: 최근 서버 + 직접 연결
        var right = new StackPanel { Width = 560 };
        right.Children.Add(Section("최근 서버"));
        if (recent.Count == 0) right.Children.Add(Ui.Txt("아직 없어요", 13, Theme.Muted));
        foreach (var r in recent)
        {
            var row = ServerRow(r.Name ?? Short(r.Url), Short(r.Url), () => Open(r.Url, r.Name), () => { M.Recent.Forget(r.Url); Refresh(); });
            right.Children.Add(row);
        }
        right.Children.Add(Section("직접 연결"));
        _manual = Ui.Input(typed, 440);
        _manual.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) Connect(); };
        right.Children.Add(Ui.HStack(8, _manual, Ui.Btn("연결", Connect, true, 15, 90, 40)));
        right.Children.Add(Ui.Txt("주소(예: 192.168.0.5:8787) 또는 commander:// 링크를 붙여넣어요", 12, Theme.Muted));
        _error = Ui.Txt("", 13, Theme.TheirsBrush);
        right.Children.Add(_error);
        Add(right, 680, 210);

        Add(Ui.Txt($"앱 버전 {_version}", 12, Theme.Muted), 40, 690);
        if (M.Busy) Add(Ui.Panel(Ui.Txt("연결하는 중…", 18, Theme.Text, FontWeights.Bold), 14), 540, 330);
    }

    private static string Short(string url) => url.Replace("https://", "").Replace("http://", "");

    private static FrameworkElement Section(string title)
    {
        var t = Ui.Txt(title, 14, Theme.Muted, FontWeights.SemiBold);
        t.Margin = new Thickness(0, 18, 0, 8);
        return t;
    }

    private FrameworkElement ServerRow(string name, string addr, Action open, Action? forget)
    {
        var info = new StackPanel { Width = forget is null ? 520 : 440 };
        var n = Ui.Txt(name, 17, Theme.Text, FontWeights.Bold); n.TextWrapping = TextWrapping.NoWrap; n.TextTrimming = TextTrimming.CharacterEllipsis;
        var a = Ui.Txt(addr, 12, Theme.Muted); a.TextWrapping = TextWrapping.NoWrap; a.TextTrimming = TextTrimming.CharacterEllipsis;
        info.Children.Add(n); info.Children.Add(a);
        var row = new Grid { Width = 540, Margin = new Thickness(0, 0, 0, 8) };
        var main = Ui.Btn("", open, false, 14, 0, 56);
        main.Content = info; main.HorizontalContentAlignment = HorizontalAlignment.Left;
        main.HorizontalAlignment = HorizontalAlignment.Stretch;
        if (forget is null) { row.Children.Add(main); return row; }
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(main);
        var del = Ui.Btn("삭제", forget, false, 13, 0, 56); Grid.SetColumn(del, 1); del.Margin = new Thickness(6, 0, 0, 0);
        row.Children.Add(del);
        return row;
    }

    private void Connect()
    {
        var text = (_manual?.Text ?? "").Trim();
        if (text.Length == 0) return;
        var link = ConnectLink.Parse(text);
        if (link is not null) { Open(link.ServerUrl, link.Name); return; }
        if (text.StartsWith("commander://", StringComparison.OrdinalIgnoreCase)) { if (_error is not null) _error.Text = "COMMANDER 서버 링크가 아니에요"; return; }
        var url = ServerUrl.Normalize(text);
        if (url is null) { if (_error is not null) _error.Text = "서버 주소를 확인해 주세요"; return; }
        Open(url, null);
    }
}
