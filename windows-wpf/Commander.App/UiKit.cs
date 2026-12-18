using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace Commander.App;

/// 앱 색과 공통 모양. iOS·웹과 같은 남색·보라 바탕에 금색 테두리.
public static class Theme
{
    public static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    public static SolidColorBrush B(string hex) { var b = new SolidColorBrush(C(hex)); b.Freeze(); return b; }
    public static SolidColorBrush B(string hex, double opacity) => B(C(hex), opacity);
    public static SolidColorBrush B(Color c, double opacity = 1) { var b = new SolidColorBrush(c) { Opacity = opacity }; b.Freeze(); return b; }

    public static readonly Color BgTop = C("#0E0C26"), BgBottom = C("#08071F");
    public static readonly Color Gold = C("#C7AB6E"), GoldHi = C("#F0D8A0");
    public static readonly Color Mine = C("#6194FF"), Theirs = C("#FF7566"), Good = C("#6BD98C"), Warn = C("#FFB84D"), Accent = C("#B040BE");
    public static readonly Brush Text = B("#F2F2F7"), Muted = B("#A0A0AD"), PanelFill = B("#1A2142"), PanelStrong = B("#2A3358");
    public static readonly Brush GoldBrush = B(Gold), GoodBrush = B(Good), WarnBrush = B(Warn), TheirsBrush = B(Theirs), MineBrush = B(Mine), AccentBrush = B(Accent);
    public static readonly Brush BoardLight = B("#2A3764"), BoardDark = B("#1B2546"), EnemyLight = B("#3B2B4F"), EnemyDark = B("#2A2040");
    public static readonly FontFamily Font = new("Malgun Gothic, Segoe UI");

    public static Color CostColor(int cost) => cost switch
    {
        <= 1 => C("#9EA3B3"), 2 => C("#2FBF6B"), 3 => C("#338FF2"), 4 => C("#B852F2"), _ => C("#F7BA38"),
    };

    public static Color RarityColor(string? rarity) => rarity switch
    {
        "uncommon" => Good, "rare" => Mine, "legendary" => C("#F2C74D"), _ => C("#B8B8B8"),
    };

    public static Color PieceColor(string? piece) => piece switch
    {
        "king" => C("#F2C74D"), "queen" => C("#E661D9"), "rook" => C("#E08061"), "bishop" => C("#59CCBF"), "knight" => C("#73B3FF"), _ => C("#B8B8C7"),
    };

    public static string PieceName(string? piece) => piece switch
    {
        "king" => "킹", "queen" => "퀸", "rook" => "룩", "bishop" => "비숍", "knight" => "나이트", "pawn" => "폰", _ => piece ?? "",
    };
}

public static class Ui
{
    private static readonly Dictionary<string, BitmapImage> Images = new();

    public static BitmapImage Image(string path)
    {
        if (Images.TryGetValue(path, out var img)) return img;
        img = new BitmapImage(new Uri("pack://application:,,,/Assets/" + path, UriKind.Absolute));
        img.Freeze();
        return Images[path] = img;
    }

    public static Brush BackgroundBrush()
    {
        var g = new LinearGradientBrush(Theme.BgTop, Theme.BgBottom, 90);
        g.Freeze();
        return g;
    }

    public static TextBlock Txt(string text, double size = 14, Brush? fg = null, FontWeight? weight = null, TextAlignment align = TextAlignment.Left)
        => new()
        {
            Text = text, FontSize = size, Foreground = fg ?? Theme.Text, FontWeight = weight ?? FontWeights.Normal,
            FontFamily = Theme.Font, TextAlignment = align, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
        };

    public static Border Panel(UIElement child, double padding = 10, double radius = 12, Brush? fill = null, Brush? stroke = null)
        => new()
        {
            Child = child, Padding = new Thickness(padding), CornerRadius = new CornerRadius(radius),
            Background = fill ?? Theme.PanelFill, BorderBrush = stroke ?? Theme.B(Theme.Gold, 0.45), BorderThickness = new Thickness(1.5),
        };

    /// 버튼: primary 는 금색 바탕, 아니면 어두운 바탕
    public static Button Btn(string text, Action onClick, bool primary = false, double size = 15, double minWidth = 0, double height = 38)
    {
        var label = Txt(text, size, primary ? Theme.B("#1A1205") : Theme.Text, FontWeights.Bold, TextAlignment.Center);
        label.TextWrapping = TextWrapping.NoWrap;
        var b = new Button
        {
            Content = label, Cursor = Cursors.Hand, Height = height, MinWidth = minWidth, Padding = new Thickness(16, 0, 16, 0),
            Template = ButtonTemplate(primary), BorderThickness = new Thickness(0),
        };
        b.Click += (_, _) => onClick();
        return b;
    }

    private static ControlTemplate ButtonTemplate(bool primary)
    {
        var tpl = new ControlTemplate(typeof(Button));
        var border = new FrameworkElementFactory(typeof(Border), "bd");
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        border.SetValue(Border.BackgroundProperty, primary
            ? new LinearGradientBrush(Theme.GoldHi, Theme.Gold, 90)
            : (Brush)Theme.PanelStrong);
        border.SetValue(Border.BorderBrushProperty, primary ? Theme.B(Color.FromArgb(90, 255, 255, 255)) : Theme.B(Theme.Gold, 0.35));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        var cp = new FrameworkElementFactory(typeof(ContentPresenter));
        cp.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        cp.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(cp);
        tpl.VisualTree = border;
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, 0.88));
        tpl.Triggers.Add(hover);
        var disabled = new Trigger { Property = UIElement.IsEnabledProperty, Value = false };
        disabled.Setters.Add(new Setter(UIElement.OpacityProperty, 0.4));
        tpl.Triggers.Add(disabled);
        return tpl;
    }

    public static TextBox Input(string text, double width, double size = 15, int maxLength = 0)
    {
        var t = new TextBox
        {
            Text = text, Width = width, FontSize = size, FontFamily = Theme.Font, Padding = new Thickness(10, 7, 10, 7),
            Background = Theme.B("#0F1530"), Foreground = Theme.Text, CaretBrush = Theme.Text, BorderBrush = Theme.B(Theme.Gold, 0.5),
            BorderThickness = new Thickness(1.5), VerticalContentAlignment = VerticalAlignment.Center,
        };
        if (maxLength > 0) t.MaxLength = maxLength;
        return t;
    }

    public static StackPanel VStack(double gap = 8, params UIElement[] kids)
    {
        var s = new StackPanel { Orientation = Orientation.Vertical };
        for (var i = 0; i < kids.Length; i++)
        {
            if (kids[i] is FrameworkElement fe && i > 0) fe.Margin = new Thickness(fe.Margin.Left, gap + fe.Margin.Top, fe.Margin.Right, fe.Margin.Bottom);
            s.Children.Add(kids[i]);
        }
        return s;
    }

    public static StackPanel HStack(double gap = 8, params UIElement[] kids)
    {
        var s = new StackPanel { Orientation = Orientation.Horizontal };
        for (var i = 0; i < kids.Length; i++)
        {
            if (kids[i] is FrameworkElement fe && i > 0) fe.Margin = new Thickness(gap + fe.Margin.Left, fe.Margin.Top, fe.Margin.Right, fe.Margin.Bottom);
            s.Children.Add(kids[i]);
        }
        return s;
    }

    public static T At<T>(this T e, double left, double top, double? width = null, double? height = null) where T : FrameworkElement
    {
        Canvas.SetLeft(e, left); Canvas.SetTop(e, top);
        if (width is not null) e.Width = width.Value;
        if (height is not null) e.Height = height.Value;
        return e;
    }

    /// 기물 그림(검은 실루엣)을 색으로 칠해서 돌려준다
    public static FrameworkElement PieceIcon(string? piece, double size, Color color)
    {
        var name = piece is "king" or "queen" or "rook" or "bishop" or "knight" or "pawn" ? piece : "pawn";
        return new Rectangle
        {
            Width = size, Height = size, Fill = new SolidColorBrush(color),
            OpacityMask = new ImageBrush(Image($"pieces/{name}.png")) { Stretch = Stretch.Uniform },
        };
    }

    /// 기물 하나: 가격 색 테두리와 바탕, 기물 그림, 이름, 별. tint 가 있으면 아래 띠로 팀 색을 보여 준다(전투).
    public static FrameworkElement Token(ChessUnitDisplay u, double side, bool selected = false, Color? tint = null)
    {
        var cost = Theme.CostColor(u.Cost);
        var grid = new Grid { Width = side, Height = side };
        var radius = side * 0.2;
        var bg = new Border
        {
            CornerRadius = new CornerRadius(radius), BorderThickness = new Thickness(selected ? 3 : Math.Max(2, side * 0.05)),
            BorderBrush = selected ? Brushes.White : Theme.B(cost),
            Background = new LinearGradientBrush(Color.FromArgb(108, cost.R, cost.G, cost.B), Color.FromArgb(30, cost.R, cost.G, cost.B), 90),
        };
        grid.Children.Add(bg);
        if (tint is { } t)
            grid.Children.Add(new Border
            {
                Height = Math.Max(3, side * 0.09), Background = Theme.B(t), VerticalAlignment = VerticalAlignment.Bottom,
                CornerRadius = new CornerRadius(0, 0, radius, radius), Margin = new Thickness(side * 0.04, 0, side * 0.04, side * 0.04),
            });
        var icon = PieceIcon(u.Piece, side * 0.5, Theme.PieceColor(u.Piece));
        icon.VerticalAlignment = VerticalAlignment.Top; icon.HorizontalAlignment = HorizontalAlignment.Center;
        icon.Margin = new Thickness(0, side * 0.08, 0, 0);
        grid.Children.Add(icon);
        var name = Txt(u.Name, Math.Max(8, side * 0.16), Theme.Text, FontWeights.Bold, TextAlignment.Center);
        name.TextWrapping = TextWrapping.NoWrap; name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.VerticalAlignment = VerticalAlignment.Bottom; name.Margin = new Thickness(2, 0, 2, side * 0.1);
        grid.Children.Add(name);
        var star = Txt(u.Star >= 2 ? "★★" : "★", Math.Max(8, side * 0.15), Theme.B("#F2C74D"));
        star.HorizontalAlignment = HorizontalAlignment.Right; star.VerticalAlignment = VerticalAlignment.Top; star.Margin = new Thickness(0, 3, 4, 0);
        grid.Children.Add(star);
        if (u.Armed)
        {
            var w = Txt("⚔", Math.Max(9, side * 0.2), Theme.WarnBrush);
            w.HorizontalAlignment = HorizontalAlignment.Left; w.VerticalAlignment = VerticalAlignment.Top; w.Margin = new Thickness(4, 2, 0, 0);
            grid.Children.Add(w);
        }
        if (u.Star >= 2) grid.Effect = new System.Windows.Media.Effects.DropShadowEffect { Color = Theme.C("#F2C74D"), BlurRadius = 8, ShadowDepth = 0, Opacity = 0.6 };
        return grid;
    }
}

/// 화면에 그릴 기물 정보 (도감에서 이름·가격·기물 종류를 찾아 둔 것)
public sealed record ChessUnitDisplay(string DefId, string Name, string Piece, int Cost, int Star, bool Armed);
