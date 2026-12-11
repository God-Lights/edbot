using System.IO;
using System.IO.Pipes;
using System.Net.Http;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Commander.Core;
using Microsoft.Win32;

namespace Commander.App;

public static class Program
{
    private static readonly string UserKey = new string(Environment.UserName.Where(char.IsLetterOrDigit).ToArray());

    [STAThread]
    public static int Main(string[] args)
    {
        var dataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "COMMANDER");
        Directory.CreateDirectory(dataDir);
        var version = CurrentVersion();

        // 화면 확인용: 서버 없이 저장해 둔 화면을 그림 파일로 저장하고 끝낸다 (CI 에서 쓴다)
        var smokeAt = Array.IndexOf(args, "--smoke");
        if (smokeAt >= 0)
        {
            var outDir = smokeAt + 1 < args.Length ? args[smokeAt + 1] : "smoke";
            return Smoke.Run(outDir, Path.Combine(Path.GetTempPath(), "commander-smoke-" + Guid.NewGuid().ToString("N")), version);
        }

        var link = ConnectLink.FindInArgs(args);

        // 한 번에 하나만: 이미 켜져 있으면 링크만 넘기고 끝낸다
        using var mutex = new Mutex(true, "Local\\COMMANDER-" + UserKey, out var first);
        if (!first)
        {
            SendToRunning(link ?? "focus");
            return 0;
        }

        try { RegisterProtocol(); } catch { /* 레지스트리를 못 써도 앱은 돈다 */ }

        var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
        app.DispatcherUnhandledException += (_, e) =>
        {
            try { File.AppendAllText(Path.Combine(dataDir, "crash.log"), $"{DateTime.Now:s} {e.Exception}\n\n"); } catch { }
            MessageBox.Show("예상하지 못한 오류가 났어요. 앱을 다시 켜 주세요.\n\n" + e.Exception.Message, "COMMANDER", MessageBoxButton.OK, MessageBoxImage.Error);
            e.Handled = true;
        };

        var tokens = new FileTokenStore(Path.Combine(dataDir, "token.bin"),
            b => ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser),
            b => ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser));
        var model = new AppModel(a => app.Dispatcher.BeginInvoke(a), dataDir, tokens);
        var window = new MainWindow(model, version);

        using var discovery = new Discovery(found => app.Dispatcher.BeginInvoke(() => window.SetFound(found)));
        discovery.Start();
        _ = CheckUpdateAsync(version, u => app.Dispatcher.BeginInvoke(() => window.SetUpdate(u)));

        using var cts = new CancellationTokenSource();
        _ = Task.Run(() => ListenForLinks(cts.Token, msg => app.Dispatcher.BeginInvoke(() =>
        {
            if (msg == "focus") { if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal; window.Activate(); }
            else window.HandleLink(msg);
        })));

        window.Show();
        if (link is not null) window.HandleLink(link);
        var code = app.Run();
        cts.Cancel();
        return code;
    }

    public static string CurrentVersion()
    {
        var info = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var v = (info ?? "0.0.0").Split('+')[0];
        return v;
    }

    private static string PipeName => "COMMANDER-link-" + UserKey;

    private static void SendToRunning(string message)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
            pipe.Connect(2000);
            var bytes = Encoding.UTF8.GetBytes(message);
            pipe.Write(bytes, 0, bytes.Length);
        }
        catch { }
    }

    private static async Task ListenForLinks(CancellationToken ct, Action<string> onMessage)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await pipe.WaitForConnectionAsync(ct).ConfigureAwait(false);
                using var ms = new MemoryStream();
                var buf = new byte[4096];
                int n;
                while ((n = await pipe.ReadAsync(buf, ct).ConfigureAwait(false)) > 0 && ms.Length < 8192) ms.Write(buf, 0, n);
                var text = Encoding.UTF8.GetString(ms.ToArray()).Trim();
                if (text.Length > 0) onMessage(text);
            }
            catch (OperationCanceledException) { return; }
            catch { await Task.Delay(500, CancellationToken.None).ConfigureAwait(false); }
        }
    }

    /// commander:// 링크를 이 앱으로 열도록 등록한다 (설치 없이 실행해도 되도록 앱이 직접 한다. 현재 사용자 영역만 쓴다)
    private static void RegisterProtocol()
    {
        var exe = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exe)) return;
        var command = $"\"{exe}\" \"%1\"";
        using var existing = Registry.CurrentUser.OpenSubKey(@"Software\Classes\commander\shell\open\command");
        if (existing?.GetValue(null) as string == command) return;
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\commander");
        key.SetValue(null, "URL:COMMANDER");
        key.SetValue("URL Protocol", "");
        using var icon = key.CreateSubKey("DefaultIcon");
        icon.SetValue(null, $"\"{exe}\",0");
        using var cmd = key.CreateSubKey(@"shell\open\command");
        cmd.SetValue(null, command);
    }

    private static async Task CheckUpdateAsync(string version, Action<AppUpdate?> done)
    {
        try
        {
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("COMMANDER-windows");
            http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
            var json = await http.GetStringAsync(Updater.ReleasesUrl).ConfigureAwait(false);
            done(Updater.Pick(json, version));
        }
        catch { /* 오프라인이면 조용히 넘어간다 */ }
    }
}
