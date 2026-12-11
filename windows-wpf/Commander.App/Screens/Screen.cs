using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Commander.Core;

namespace Commander.App.Screens;

/// 설계 크기 1280x720 한 화면. MainWindow 가 Viewbox 로 창 크기에 맞춰 늘이고 줄인다.
public abstract class Screen
{
    public const double W = 1280, H = 720;
    protected readonly AppModel M;
    public Canvas Root { get; } = new() { Width = W, Height = H };

    protected Screen(AppModel model) => M = model;

    /// 상태가 바뀌었다: 화면을 다시 그린다
    public abstract void Refresh();
    public virtual void Dispose() { }

    protected void Clear() => Root.Children.Clear();
    protected T Add<T>(T e, double x, double y, double? w = null, double? h = null) where T : FrameworkElement
    {
        Root.Children.Add(e.At(x, y, w, h));
        return e;
    }

    /// 윗줄 머리띠: 양쪽 이름과 승수, 가운데 라운드와 남은 시간, 항복 단추
    protected void AddHeader(RoomSnapshot room, ChessSnapshot chess, int seat, Action? onSurrender)
    {
        var mine = room.Players.FirstOrDefault(p => p.Seat == seat)?.Name ?? "나";
        var theirs = room.Players.FirstOrDefault(p => p.Seat != seat)?.Name ?? "상대";
        var panel = new Border
        {
            Width = 1256, Height = 62, CornerRadius = new CornerRadius(12), Background = Theme.PanelFill,
            BorderBrush = Theme.B(Theme.Gold, 0.45), BorderThickness = new Thickness(1.5),
        };
        Add(panel, 12, 8);
        Add(SidePill(mine, chess, seat, Theme.Mine), 24, 16);
        Add(SidePill(theirs, chess, 1 - seat, Theme.Theirs), 640 + 120, 16);

        var center = new StackPanel { Width = 220, HorizontalAlignment = HorizontalAlignment.Center };
        string title = chess.Deathmatch is { } dm ? (dm > 1 ? $"데스매치 {dm}" : "데스매치") : $"라운드 {chess.Round} / {chess.MaxRounds}" + (room.Mobius == true ? " ∞" : "");
        center.Children.Add(Ui.Txt(title, 18, chess.Deathmatch is not null ? Theme.TheirsBrush : Theme.Text, FontWeights.Bold, TextAlignment.Center));
        var time = Ui.Txt("", 13, Theme.Muted, null, TextAlignment.Center);
        time.Tag = "timer";
        center.Children.Add(time);
        Add(center, 640 - 110 - 40, 12);
        TimerLabel = time; TimerPhase = room.Phase;

        if (onSurrender is not null) Add(Ui.Btn("항복", onSurrender, false, 14, 70, 34), 1180, 22);
    }

    protected TextBlock? TimerLabel; protected string TimerPhase = "";

    /// 남은 시간 글자만 갱신한다 (MainWindow 의 타이머가 부른다)
    public void Tick()
    {
        if (TimerLabel is null) return;
        var ms = M.RemainingMs();
        TimerLabel.Text = $"{PhaseName(TimerPhase)} {(ms is null ? "-" : Math.Ceiling(ms.Value / 1000.0) + "초")}";
    }

    public static string PhaseName(string phase) => phase switch { "lobby" => "로비", "prep" => "준비", "combat" => "전투", "result" => "결과", _ => phase };

    private FrameworkElement SidePill(string name, ChessSnapshot chess, int side, Color color)
    {
        var wins = side < chess.RoundWins.Length ? chess.RoundWins[side] : 0;
        var grid = new Grid { Width = 360, Height = 44 };
        grid.Children.Add(new Border { CornerRadius = new CornerRadius(10), Background = Theme.B(color, 0.18), BorderBrush = Theme.B(color, 0.7), BorderThickness = new Thickness(1.5) });
        var nameText = Ui.Txt(name, 16, Theme.Text, FontWeights.Bold);
        nameText.TextWrapping = TextWrapping.NoWrap; nameText.TextTrimming = TextTrimming.CharacterEllipsis;
        nameText.Margin = new Thickness(12, 0, 0, 0); nameText.MaxWidth = 170; nameText.HorizontalAlignment = HorizontalAlignment.Left;
        grid.Children.Add(nameText);
        if (chess.WinTarget is { } target)
        {
            var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            for (var i = 0; i < target; i++)
                dots.Children.Add(new System.Windows.Shapes.Ellipse
                {
                    Width = 14, Height = 14, Margin = new Thickness(3, 0, 0, 0), Fill = i < wins ? Theme.B(color) : Theme.B(Color.FromArgb(40, 255, 255, 255)),
                    Stroke = Theme.B(color, 0.8), StrokeThickness = 1.2,
                });
            grid.Children.Add(dots);
        }
        else
        {
            var hp = side == M.Seat ? chess.Me?.Hp : chess.Opponent?.Hp;
            var t = Ui.Txt($"HP {hp ?? 0}", 15, Theme.Text, FontWeights.Bold); t.HorizontalAlignment = HorizontalAlignment.Right; t.Margin = new Thickness(0, 0, 12, 0);
            grid.Children.Add(t);
        }
        return grid;
    }
}
