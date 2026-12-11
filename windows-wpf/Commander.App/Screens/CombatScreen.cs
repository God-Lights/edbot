using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Commander.Core;

namespace Commander.App.Screens;

/// 전투 단계: 서버가 기록해 보낸 전투를 박자별로 재생한다. 내 쪽이 항상 아래에 보인다.
public sealed class CombatScreen : Screen
{
    private const double Cell = 78, BoardX = 24, BoardY = 82;
    private readonly Canvas _units = new() { Width = Cell * 8, Height = Cell * 8, IsHitTestVisible = false };
    private readonly Canvas _fx = new() { Width = Cell * 8, Height = Cell * 8, IsHitTestVisible = false };
    private readonly Dictionary<int, UnitVisual> _visuals = new();
    private ChessCombatSnapshot? _bound;
    private bool _hooked;

    public CombatScreen(AppModel model) : base(model) { }

    public override void Dispose()
    {
        if (_hooked) { CompositionTarget.Rendering -= OnFrame; _hooked = false; }
    }

    public override void Refresh()
    {
        Clear();
        var room = M.Room; var chess = M.Chess; var combat = chess?.Combat;
        if (room is null || chess is null) return;
        AddHeader(room, chess, M.Seat, () =>
        {
            if (MessageBox.Show("바로 패배해요.", "항복할까요?", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) M.Surrender();
        });
        if (combat is null)
        {
            Add(Ui.Txt("전투를 불러오는 중…", 18, Theme.Muted, null, TextAlignment.Center), 0, 330, W);
            return;
        }
        if (!ReferenceEquals(_bound, combat)) { _bound = combat; _visuals.Clear(); }
        AddBoardBase(room, combat);
        Add(_units, BoardX, BoardY);
        Add(_fx, BoardX, BoardY);
        AddSide(chess, combat);
        if (!_hooked) { CompositionTarget.Rendering += OnFrame; _hooked = true; }
        Tick();
        Draw();
    }

    private (double x, double y) Disp(double x, double y) => M.Seat == 0 ? (x, y) : (7 - x, 7 - y);

    private void AddBoardBase(RoomSnapshot room, ChessCombatSnapshot combat)
    {
        var board = new Canvas { Width = Cell * 8, Height = Cell * 8 };
        for (var row = 0; row < 8; row++)
            for (var col = 0; col < 8; col++)
            {
                var dark = (row + col) % 2 == 1;
                var mineSide = row >= 4;
                board.Children.Add(new Rectangle { Width = Cell, Height = Cell, Fill = mineSide ? (dark ? Theme.BoardDark : Theme.BoardLight) : (dark ? Theme.EnemyDark : Theme.EnemyLight) }.At(col * Cell, row * Cell));
            }
        if (combat.Mobius == true)
        {
            board.Children.Add(new Rectangle { Width = Cell * 0.5, Height = Cell * 8, Fill = new LinearGradientBrush(Color.FromArgb(140, 176, 64, 190), Colors.Transparent, 0) }.At(0, 0));
            board.Children.Add(new Rectangle { Width = Cell * 0.5, Height = Cell * 8, Fill = new LinearGradientBrush(Colors.Transparent, Color.FromArgb(140, 176, 64, 190), 0) }.At(Cell * 7.5, 0));
        }
        var mined = combat.MinedTiles((int)Math.Floor(M.PlaybackPosition(combat)));
        for (var i = 0; i < combat.Tiles.Length; i++)
        {
            if (mined.Contains(i)) continue;
            var t = combat.Tiles[i];
            var (dx, dy) = Disp(t.X, t.Y);
            var color = Theme.RarityColor(M.Material(t.Material)?.Rarity);
            var gem = new Polygon
            {
                Points = new PointCollection { new(Cell * 0.5, Cell * 0.2), new(Cell * 0.72, Cell * 0.5), new(Cell * 0.5, Cell * 0.8), new(Cell * 0.28, Cell * 0.5) },
                Fill = Theme.B(color, 0.85), Stroke = Brushes.White, StrokeThickness = 1,
            };
            board.Children.Add(gem.At(dx * Cell, dy * Cell));
        }
        var frame = new Border { Child = board, BorderBrush = Theme.GoldBrush, BorderThickness = new Thickness(2) };
        Add(frame, BoardX - 2, BoardY - 2);
    }

    private void AddSide(ChessSnapshot chess, ChessCombatSnapshot combat)
    {
        const double x = 680, w = 588;
        Add(TeamPanel("내 기물", Theme.Mine, combat.Boards.ElementAtOrDefault(M.Seat) ?? Array.Empty<ChessCombatPlacement>()), x, 82, w);
        Add(TeamPanel("상대 기물", Theme.Theirs, combat.Boards.ElementAtOrDefault(1 - M.Seat) ?? Array.Empty<ChessCombatPlacement>()), x, 82 + 196, w);
        var syn = new StackPanel();
        syn.Children.Add(Ui.Txt("내 시너지", 13, Theme.Muted, FontWeights.SemiBold));
        var names = chess.Me?.Synergies.Select(id => M.Synergy(id)?.NameKo ?? id).ToArray() ?? Array.Empty<string>();
        syn.Children.Add(Ui.Txt(names.Length == 0 ? "없음" : string.Join(" · ", names), 13, Theme.Text));
        Add(Ui.Panel(syn, 10), x, 82 + 392, w);
        var tip = Ui.Txt($"박자 {combat.Beats}번 · {combat.SuddenDeathBeat}박자부터 돌발 사망 (모두 체력이 줄어요)", 12, Theme.Muted);
        Add(tip, x, 82 + 392 + 80, w);
    }

    private FrameworkElement TeamPanel(string title, Color color, ChessCombatPlacement[] placements)
    {
        var wrap = new WrapPanel { Width = w_inner };
        foreach (var p in placements)
        {
            var tok = Ui.Token(M.Display(p.DefId, p.Star), 58, false, color);
            tok.Margin = new Thickness(0, 0, 6, 6);
            tok.ToolTip = M.Unit(p.DefId)?.NameKo;
            wrap.Children.Add(tok);
        }
        var st = new StackPanel();
        st.Children.Add(Ui.Txt(title, 13, Theme.B(color), FontWeights.Bold));
        st.Children.Add(placements.Length == 0 ? Ui.Txt("없음", 12, Theme.Muted) : wrap);
        return Ui.Panel(st, 10);
    }
    private const double w_inner = 560;

    // ---- 재생 ----
    private void OnFrame(object? sender, EventArgs e) => Draw();

    private void Draw()
    {
        var combat = M.Chess?.Combat;
        if (combat is null || _bound is null) return;
        var pos = M.PlaybackPosition(combat);
        var k = (int)Math.Floor(pos);
        var age = pos - k;
        _fx.Children.Clear();

        // 효과: 공격(흰 선)·능력(보라 선)
        if (pos < combat.Beats)
        {
            foreach (var ev in combat.Events.Where(e => e.Beat == k + 1 && (e.Kind is "attack" or "ability") && e.Target >= 0))
            {
                var a = combat.Interpolated(pos, ev.Unit); var b = combat.Interpolated(pos, ev.Target);
                if (a is null || b is null) continue;
                var (ax, ay) = Disp(a.X, a.Y); var (bx, by) = Disp(b.X, b.Y);
                _fx.Children.Add(new Line
                {
                    X1 = (ax + 0.5) * Cell, Y1 = (ay + 0.5) * Cell, X2 = (bx + 0.5) * Cell, Y2 = (by + 0.5) * Cell,
                    Stroke = ev.Kind == "ability" ? Theme.AccentBrush : Brushes.White, StrokeThickness = ev.Kind == "ability" ? 4 : 2, Opacity = (1 - age) * 0.8,
                });
            }
            foreach (var ev in combat.Events.Where(e => e.Beat == k + 1 && (e.Kind is "ability" or "surface")))
            {
                var a = combat.FrameUnit(k, ev.Unit);
                if (a is null) continue;
                var (ax, ay) = Disp(a.X, a.Y);
                var size = Cell * (0.5 + 1.3 * age);
                _fx.Children.Add(new Ellipse { Width = size, Height = size, Stroke = ev.Kind == "surface" ? Theme.B("#59CCBF") : Theme.AccentBrush, StrokeThickness = 3, Opacity = Math.Max(0, 1 - age / 0.7) }
                    .At((ax + 0.5) * Cell - size / 2, (ay + 0.5) * Cell - size / 2));
            }
        }

        // 기물
        for (var i = 0; i < combat.Units.Length; i++)
        {
            var frame = combat.Interpolated(pos, i);
            if (frame is null || !frame.Alive) { if (_visuals.TryGetValue(i, out var gone)) gone.Host.Visibility = Visibility.Collapsed; continue; }
            if (!_visuals.TryGetValue(i, out var v))
            {
                v = new UnitVisual(this, i);
                _visuals[i] = v;
                _units.Children.Add(v.Host);
            }
            v.Update(combat, frame, pos, k, age);
        }

        // 피해·회복 숫자
        for (var j = k - 1; j <= k; j++)
        {
            if (j < 0 || j >= combat.Beats) continue;
            for (var i = 0; i < combat.Units.Length; i++)
            {
                var a = combat.FrameUnit(j, i); var b = combat.FrameUnit(j + 1, i);
                if (a is null || b is null || !a.Alive) continue;
                var delta = b.Hp - a.Hp; var fa = pos - j;
                if (Math.Abs(delta) < 1 || fa < 0 || fa >= 1) continue;
                var (px, py) = Disp(a.X, a.Y);
                var own = combat.Units[i].Seat == M.Seat;
                var brush = delta < 0 ? (own ? Theme.B("#FFB3A8") : Theme.B("#FFF2A8")) : Theme.GoodBrush;
                var t = Ui.Txt(delta < 0 ? $"-{(int)Math.Round(-delta)}" : $"+{(int)Math.Round(delta)}", 20, brush, FontWeights.ExtraBold);
                t.Opacity = 1 - fa; t.IsHitTestVisible = false;
                t.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Colors.Black, BlurRadius = 3, ShadowDepth = 0, Opacity = 1 };
                _fx.Children.Add(t.At((px + 0.2) * Cell, (py + 0.15 - fa * 0.55) * Cell));
            }
        }

        // 라운드 결과 띠
        if (pos >= combat.Beats)
        {
            var (text, brush) = combat.Winner is not { } w ? ("무승부", Theme.Muted) : w == M.Seat ? ("라운드 승리", Theme.GoodBrush) : ("라운드 패배", Theme.TheirsBrush);
            var label = Ui.Txt(text, 40, brush, FontWeights.ExtraBold, TextAlignment.Center);
            var bar = new Border { Child = label, Background = Theme.B(Colors.Black, 0.6), CornerRadius = new CornerRadius(30), Padding = new Thickness(30, 8, 30, 8) };
            bar.Measure(new Size(Cell * 8, Cell * 8));
            _fx.Children.Add(bar.At((Cell * 8 - bar.DesiredSize.Width) / 2, Cell * 4 - bar.DesiredSize.Height / 2));
        }
    }

    /// 판 위 기물 하나의 모습 (한 번 만들어 두고 위치·체력만 바꾼다)
    private sealed class UnitVisual
    {
        private readonly CombatScreen _s;
        private readonly int _index;
        public readonly Canvas Host = new() { Width = Cell, Height = Cell, IsHitTestVisible = false };
        private string? _form;
        private FrameworkElement? _token;
        private readonly Rectangle _hpBack = new() { Height = 6, Fill = Theme.B(Colors.Black, 0.7), RadiusX = 2, RadiusY = 2 };
        private readonly Rectangle _hp = new() { Height = 6, RadiusX = 2, RadiusY = 2 };
        private readonly Rectangle _shield = new() { Height = 6, Fill = Brushes.White, RadiusX = 2, RadiusY = 2 };
        private readonly Rectangle _mana = new() { Height = 3, Fill = Theme.B("#59A8FF"), RadiusX = 1, RadiusY = 1 };

        public UnitVisual(CombatScreen s, int index)
        {
            _s = s; _index = index;
            Host.Children.Add(_hpBack); Host.Children.Add(_hp); Host.Children.Add(_shield); Host.Children.Add(_mana);
        }

        public void Update(ChessCombatSnapshot combat, ChessFrameUnit frame, double pos, int k, double age)
        {
            var unit = combat.Units[_index];
            var (formId, maxHp) = unit.Form(frame.Promoted);
            if (_form != formId)
            {
                if (_token is not null) Host.Children.Remove(_token);
                var tint = unit.Seat == _s.M.Seat ? Theme.Mine : Theme.Theirs;
                _token = Ui.Token(_s.M.Display(formId, unit.Star, unit.Weapon is not null), Cell * 0.88, false, tint);
                _token.IsHitTestVisible = false;
                Host.Children.Insert(0, _token.At(Cell * 0.06, Cell * 0.06));
                _form = formId;
            }
            var (px, py) = _s.Disp(frame.X, frame.Y);
            var dying = combat.FrameUnit(k + 1, _index)?.Alive == false;
            var fade = dying ? Math.Max(0, 1 - age) : 1;

            // 공격하는 기물이 대상 쪽으로 몸을 내밀었다가 돌아온다
            double lx = 0, ly = 0;
            if (age < 0.26 && pos < combat.Beats)
            {
                var ev = combat.Events.FirstOrDefault(e => e.Beat == k + 1 && e.Kind == "attack" && e.Unit == _index && e.Target >= 0);
                var tf = ev is null ? null : combat.FrameUnit(k, ev.Target);
                if (tf is not null)
                {
                    var (tx, ty) = _s.Disp(tf.X, tf.Y);
                    var dx = tx - px; var dy = ty - py; var len = Math.Max(0.001, Math.Sqrt(dx * dx + dy * dy));
                    var power = Math.Sin(Math.PI * age / 0.26) * Cell * 0.22;
                    lx = dx / len * power; ly = dy / len * power;
                }
            }
            Canvas.SetLeft(Host, px * Cell + lx); Canvas.SetTop(Host, py * Cell + ly);
            Host.Visibility = Visibility.Visible;
            Host.Opacity = fade * frame.Fade * (frame.Ghost ? 0.5 : 1);
            var scale = dying ? 0.55 + 0.45 * fade : 1;
            Host.RenderTransformOrigin = new Point(0.5, 0.5);
            Host.RenderTransform = new ScaleTransform(scale, scale);

            var width = Cell * 0.84; var left = Cell * 0.08;
            var ratio = maxHp > 0 ? Math.Clamp(frame.Hp / maxHp, 0, 1) : 0;
            var shield = maxHp > 0 ? Math.Min(1 - ratio, frame.Shield / maxHp) : 0;
            Place(_hpBack, left, 1, width);
            Place(_hp, left, 1, width * ratio);
            _hp.Fill = unit.Seat == _s.M.Seat ? Theme.GoodBrush : Theme.TheirsBrush;
            Place(_shield, left + width * ratio, 1, width * Math.Max(0, shield));
            var info = _s.M.Unit(formId);
            var energyMax = info is null || info.Passive ? (double?)null : info.Cost switch { <= 1 => 60, 2 => 80, 3 => 100, _ => 120 };
            Place(_mana, left, 8, energyMax is null ? 0 : width * Math.Clamp(frame.Energy / energyMax.Value, 0, 1));
        }

        private static void Place(Rectangle r, double left, double top, double width)
        {
            r.Width = Math.Max(0, width); Canvas.SetLeft(r, left); Canvas.SetTop(r, top);
        }
    }
}
