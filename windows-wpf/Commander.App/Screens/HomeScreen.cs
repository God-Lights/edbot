using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Commander.Core;

namespace Commander.App.Screens;

/// 서버에 들어온 뒤의 로비: 로그인, 빠른 대전, 방 만들기·코드 입장, 봇 연습
public sealed class HomeScreen : Screen
{
    private readonly Action<string> _openUrl;
    private TextBox? _code;
    private TextBox? _name;
    private string _level = "";
    private bool _mobius;

    public HomeScreen(AppModel model, Action<string> openUrl) : base(model) => _openUrl = openUrl;

    public override void Refresh()
    {
        var code = _code?.Text ?? "";
        var name = _name?.Text ?? M.PlayerName;
        Clear();
        Add(new Image { Source = Ui.Image("logo.png"), Stretch = Stretch.Uniform }, 40, 28, 130, 126);
        Add(Ui.Txt("COMMANDER", 34, Theme.Text, FontWeights.Bold), 186, 44);
        Add(Ui.Txt("체스판 자동 전투 · 2인 실시간 대전", 15, Theme.Muted), 190, 94);

        // 서버 줄
        var info = M.Info;
        var serverLine = Ui.HStack(12,
            Ui.Txt($"{M.ServerName ?? M.ServerUrl}", 15, Theme.Text, FontWeights.Bold),
            Ui.Txt((M.ServerUrl ?? "").Replace("https://", "").Replace("http://", ""), 12, Theme.Muted),
            Ui.Btn("서버 바꾸기", () => M.LeaveServer(), false, 13, 0, 32));
        Add(Ui.Panel(serverLine, 8), 700, 40);
        if (M.Status == ConnStatus.Connecting) Add(Ui.Txt("방에 들어가는 중…", 15, Theme.WarnBrush, FontWeights.Bold), 700, 100);

        // 로그인 칸
        var login = new StackPanel { Width = 360 };
        if (M.User is { } u)
        {
            login.Children.Add(Ui.Txt($"{u.Nickname}", 20, Theme.Text, FontWeights.Bold));
            login.Children.Add(Ui.Txt("GL 계정으로 로그인했어요. 전적이 남아요.", 12, Theme.Muted));
            login.Children.Add(MarginTop(Ui.Btn("로그아웃", () => _ = M.LogoutAsync(), false, 13, 0, 32), 8));
        }
        else if (M.Info?.AuthMode == "open")
        {
            login.Children.Add(Ui.Txt("이 서버는 이름만으로 들어가요.", 13, Theme.Muted));
        }
        else
        {
            login.Children.Add(Ui.Txt(M.Info?.AuthMode == "gl" ? "이 서버는 GL 계정 로그인이 필요해요." : "GL 계정으로 로그인하면 전적이 남아요.", 13, Theme.Muted));
            if (M.LoggingIn)
            {
                login.Children.Add(MarginTop(Ui.Txt("브라우저에서 로그인하고 돌아오세요… 기다리는 중", 14, Theme.WarnBrush, FontWeights.Bold), 8));
                login.Children.Add(MarginTop(Ui.Btn("취소", () => M.CancelLogin(), false, 13, 0, 32), 8));
            }
            else login.Children.Add(MarginTop(Ui.Btn("로그인하기", () => _ = M.LoginAsync(_openUrl), true, 15, 0, 40), 8));
        }
        Add(Ui.Panel(login, 14), 40, 190);

        // 이름 (이름만으로 들어갈 수 있을 때)
        if (M.User is null && M.Info?.AuthMode != "gl")
        {
            _name = Ui.Input(name, 330, 16, 16);
            _name.TextChanged += (_, _) => M.PlayerName = string.IsNullOrWhiteSpace(_name.Text) ? "Player" : _name.Text.Trim();
            Add(Ui.Panel(Ui.VStack(6, Ui.Txt("이름", 12, Theme.Muted), _name), 14), 40, 330);
        }

        // 가운데: 대전
        var play = new StackPanel { Width = 380 };
        play.Children.Add(Ui.Txt("대전", 14, Theme.Muted, FontWeights.SemiBold));
        var quickTitle = M.Queueing ? M.QuickText : "게임 찾기 (비슷한 실력의 상대와 1:1)";
        play.Children.Add(MarginTop(M.Queueing
            ? Ui.Btn(M.QuickText + "  (눌러서 취소)", () => M.CancelQuick(), false, 15, 380, 56)
            : Ui.Btn(quickTitle, () => _ = M.QuickMatchAsync(), true, 15, 380, 56), 8));
        play.Children.Add(MarginTop(Ui.Btn("방 만들기 (친구와 방 코드로)", () => _ = M.CreateRoomAsync(_mobius), false, 15, 380, 48), 8));
        var mobius = new CheckBox { Content = Ui.Txt("방을 무한 모드로", 13, Theme.Text), IsChecked = _mobius, Margin = new Thickness(0, 8, 0, 0) };
        mobius.Click += (_, _) => _mobius = mobius.IsChecked == true;
        play.Children.Add(mobius);
        _code = Ui.Input(code, 220, 22, 4);
        _code.CharacterCasing = CharacterCasing.Upper;
        _code.KeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Enter) _ = M.JoinAsync(_code.Text); };
        play.Children.Add(MarginTop(Ui.HStack(8, _code, Ui.Btn("입장", () => _ = M.JoinAsync(_code.Text), false, 15, 70, 44)), 12));
        play.Children.Add(Ui.Txt("친구가 알려준 4자리 방 코드를 넣어요", 12, Theme.Muted));
        Add(Ui.Panel(play, 16), 440, 190);

        // 오른쪽: 봇 연습
        var bots = new StackPanel { Width = 360 };
        bots.Children.Add(Ui.Txt("혼자 연습 (봇과)", 14, Theme.Muted, FontWeights.SemiBold));
        var level = new ComboBox { Width = 200, FontSize = 14, Margin = new Thickness(0, 8, 0, 8) };
        foreach (var (key, text) in new[] { ("", "봇 난이도: 기본"), ("easy", "쉬움"), ("normal", "보통"), ("hard", "어려움") }) level.Items.Add(new ComboBoxItem { Content = text, Tag = key, IsSelected = key == _level });
        level.SelectionChanged += (_, _) => _level = (level.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
        bots.Children.Add(level);
        bots.Children.Add(MarginTop(Ui.Btn("연습 대전 — 쉬운 캐릭터", () => _ = M.JoinAsync("ADMN", _level), false, 15, 360, 48), 6));
        bots.Children.Add(MarginTop(Ui.Btn("전체 대전 — 모든 캐릭터", () => _ = M.JoinAsync("ADMF", _level), false, 15, 360, 48), 8));
        bots.Children.Add(MarginTop(Ui.Btn("무한 대전 — 뫼비우스 규칙", () => _ = M.JoinAsync("ADMX", _level), false, 15, 360, 48), 8));
        Add(Ui.Panel(bots, 16), 850, 190);

        Add(Ui.Txt(M.Catalog is null ? "도감을 불러오지 못했어요. 서버를 다시 골라 주세요." : $"캐릭터 {M.Catalog.Units.Length}명 · 도감 불러옴", 12, Theme.Muted), 40, 690);
    }

    private static FrameworkElement MarginTop(FrameworkElement e, double top) { e.Margin = new Thickness(e.Margin.Left, top, e.Margin.Right, e.Margin.Bottom); return e; }
}
