using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Commander.App.Screens;
using Commander.Core;

namespace Commander.App;

/// 창 하나. 1280x720 설계 화면을 Viewbox 로 창 크기에 맞춰 늘이고 줄인다.
public sealed class MainWindow : Window
{
    private readonly AppModel _m;
    private readonly Grid _host = new() { Width = Screen.W, Height = Screen.H };
    private readonly Border _toast;
    private readonly TextBlock _toastText;
    private readonly DispatcherTimer _timer;
    private Screens.Screen? _screen;
    private string _kind = "";
    private WindowState _beforeFull;
    private IReadOnlyList<FoundServer> _found = Array.Empty<FoundServer>();
    private AppUpdate? _update;
    private readonly string _version;

    public MainWindow(AppModel model, string version)
    {
        _m = model; _version = version;
        Title = "COMMANDER";
        Width = 1280; Height = 760; MinWidth = 860; MinHeight = 520;
        Background = Ui.BackgroundBrush();
        Icon = null;
        _toastText = Ui.Txt("", 16, Theme.Text, FontWeights.SemiBold, TextAlignment.Center);
        _toast = new Border { Child = _toastText, Background = Theme.B("#101530"), BorderBrush = Theme.GoldBrush, BorderThickness = new Thickness(1.5), CornerRadius = new CornerRadius(10), Padding = new Thickness(18, 10, 18, 10), Visibility = Visibility.Collapsed, MaxWidth = 900, IsHitTestVisible = false };
        var stack = new Grid { Width = Screen.W, Height = Screen.H, ClipToBounds = true };
        stack.Children.Add(_host);
        _toast.VerticalAlignment = VerticalAlignment.Bottom; _toast.HorizontalAlignment = HorizontalAlignment.Center; _toast.Margin = new Thickness(0, 0, 0, 24);
        stack.Children.Add(_toast);
        Content = new Viewbox { Child = stack, Stretch = Stretch.Uniform };
        _m.Changed += OnChanged;
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        _timer.Tick += (_, _) => _screen?.Tick();
        _timer.Start();
        KeyDown += OnKeyDown;
        Closed += (_, _) => { _timer.Stop(); _screen?.Dispose(); _m.Conn.Stop(); };
        Loaded += (_, _) => OnChanged();
    }

    public void SetFound(IReadOnlyList<FoundServer> found) { _found = found; if (_kind == "launcher") _screen?.Refresh(); }
    public void SetUpdate(AppUpdate? update) { _update = update; if (_kind == "launcher") _screen?.Refresh(); }

    /// commander://connect?url=... 링크를 받았다 (앱이 이미 켜져 있을 때도 온다)
    public void HandleLink(string link)
    {
        var parsed = ConnectLink.Parse(link);
        if (parsed is null) { _m.Toast("COMMANDER 서버 링크가 아니에요"); return; }
        if (_m.Room is not null || _m.ServerUrl is not null)
        {
            var r = MessageBox.Show(this, $"{parsed.Name ?? parsed.ServerUrl} 서버로 옮길까요?", "서버 옮기기", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (r != MessageBoxResult.Yes) return;
            _m.LeaveServer();
        }
        _ = _m.SelectServerAsync(parsed.ServerUrl, parsed.Name);
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private string KindOf()
    {
        if (_m.ServerUrl is null) return "launcher";
        var room = _m.Room;
        if (room is null) return "home";
        return room.Phase switch { "prep" => "prep", "combat" => "combat", "result" => "result", _ => "room" };
    }

    private void OnChanged()
    {
        var kind = KindOf();
        if (kind != _kind || _screen is null)
        {
            _screen?.Dispose();
            _screen = kind switch
            {
                "launcher" => new LauncherScreen(_m, () => _found, () => _update, Shell.OpenUrl, _version),
                "home" => new HomeScreen(_m, Shell.OpenUrl),
                "prep" => new PrepScreen(_m),
                "combat" => new CombatScreen(_m),
                "result" => new ResultScreen(_m),
                _ => new RoomScreen(_m),
            };
            _kind = kind;
            _host.Children.Clear();
            _host.Children.Add(_screen.Root);
        }
        _screen.Refresh();
        _toastText.Text = _m.Message ?? "";
        _toast.Visibility = _m.Message is null ? Visibility.Collapsed : Visibility.Visible;
        Title = _m.ServerName is { } n ? $"COMMANDER · {n}" : "COMMANDER";
    }

    private void ToggleFullscreen()
    {
        if (WindowStyle == WindowStyle.None) { WindowStyle = WindowStyle.SingleBorderWindow; WindowState = _beforeFull; ResizeMode = ResizeMode.CanResize; }
        else { _beforeFull = WindowState; WindowState = WindowState.Normal; WindowStyle = WindowStyle.None; WindowState = WindowState.Maximized; }
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key == Key.F11 || (key == Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))) { ToggleFullscreen(); e.Handled = true; }
        else if (key == Key.Escape && WindowStyle == WindowStyle.None) { ToggleFullscreen(); e.Handled = true; }
        else if (key == Key.L && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift)) { _m.LeaveServer(); e.Handled = true; }
    }

    /// 지금 화면을 그림 파일로 저장한다 (--smoke 와 CI 화면 확인용)
    public void SaveScreenshot(string path)
    {
        var root = (FrameworkElement)((Viewbox)Content).Child;
        Shell.SavePng(root, (int)Screen.W, (int)Screen.H, path, Ui.BackgroundBrush());
    }
}

public static class Shell
{
    public static void OpenUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || (u.Scheme != Uri.UriSchemeHttps && u.Scheme != Uri.UriSchemeHttp)) return;
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true }); } catch { }
    }

    /// 화면 요소를 PNG 로 저장한다
    public static void SavePng(FrameworkElement element, int width, int height, string path, Brush background)
    {
        var wrap = new Border { Width = width, Height = height, Background = background, Child = null };
        // 이미 다른 부모에 있는 요소는 그대로 그린다
        element.Measure(new Size(width, height));
        element.Arrange(new Rect(0, 0, width, height));
        element.UpdateLayout();
        var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen()) dc.DrawRectangle(background, null, new Rect(0, 0, width, height));
        bmp.Render(dv);
        bmp.Render(element);
        var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
        enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var fs = File.Create(path);
        enc.Save(fs);
    }
}
