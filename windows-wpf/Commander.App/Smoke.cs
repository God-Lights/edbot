using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using Commander.Core;

namespace Commander.App;

/// 서버 없이 앱에 담긴 고정 데이터로 화면을 띄워 PNG 로 저장한다. CI 가 윈도우에서 화면이 실제로 그려지는지 보려고 쓴다.
public static class Smoke
{
    private static T Load<T>(string name)
    {
        var info = Application.GetResourceStream(new Uri($"pack://application:,,,/Assets/demo/{name}"))
                   ?? throw new FileNotFoundException(name);
        using var s = info.Stream;
        return Json.Parse<T>(new StreamReader(s).ReadToEnd())!;
    }

    private sealed record DemoFile(string T, string PlayerId, string Token, RoomSnapshot Room);

    public static int Run(string outDir, string dataDir, string version)
    {
        Directory.CreateDirectory(dataDir);
        Directory.CreateDirectory(outDir);
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var failures = new List<string>();
        try
        {
            var catalog = Load<ChessCatalog>("demo-catalog.json");
            var prep = Load<DemoFile>("demo-prep.json");
            var combat = Load<DemoFile>("demo-combat.json");

            var model = new AppModel(a => a(), dataDir, new MemoryTokenStore());
            var window = new MainWindow(model, version) { Width = 1280, Height = 720 };
            window.Show();

            void Shot(string name, Action setup)
            {
                try
                {
                    setup();
                    window.UpdateLayout();
                    Pump();
                    window.SaveScreenshot(Path.Combine(outDir, name + ".png"));
                    Console.WriteLine("saved " + name);
                }
                catch (Exception e) { failures.Add($"{name}: {e}"); Console.Error.WriteLine($"FAILED {name}: {e}"); }
            }

            window.SetFound(new[] { new FoundServer("내 컴퓨터 서버", "http://192.168.0.12:8787", false), new FoundServer("교실 서버", "http://192.168.0.40:8787", true) });
            Shot("1-launcher", () => { });
            Shot("2-home", () => model.LoadDemoServerOnly(catalog));
            Shot("3-prep", () => model.LoadDemo(catalog, prep.Room, prep.PlayerId));
            Shot("4-combat", () =>
            {
                model.LoadDemo(catalog, combat.Room, combat.PlayerId);
                var beats = combat.Room.Chess?.Combat?.Beats ?? 1;
                model.DemoPosition = Math.Max(1, beats / 2.0);
                model.DemoRemainingMs = 12000;
                model.Notify();
            });
            Shot("5-result", () =>
            {
                model.DemoPosition = null; model.DemoRemainingMs = null;
                var result = new ResultSnapshot(new RatingChange?[] { new(1500, 1516), new(1500, 1484) }, 0, "경기 종료", new[] { 8, 5 }, new[] { 12, 9 });
                model.LoadDemo(catalog, prep.Room with { Phase = "result", Result = result }, prep.PlayerId);
            });
        }
        catch (Exception e) { failures.Add(e.ToString()); Console.Error.WriteLine(e); }
        app.Shutdown();
        return failures.Count == 0 ? 0 : 1;
    }

    /// 화면이 다 그려질 때까지 기다린다
    private static void Pump()
    {
        var frame = new DispatcherFrame();
        Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() => frame.Continue = false));
        Dispatcher.PushFrame(frame);
    }
}
