using Commander.Core;
using Zeroconf;

namespace Commander.App;

/// 같은 와이파이에서 서버 앱을 찾는다 (mDNS _commander._tcp). 몇 초마다 다시 훑어서 사라진 서버는 목록에서 뺀다.
public sealed class Discovery : IDisposable
{
    private readonly Action<IReadOnlyList<FoundServer>> _onChange;
    private readonly CancellationTokenSource _cts = new();
    private IReadOnlyList<FoundServer> _last = Array.Empty<FoundServer>();

    public Discovery(Action<IReadOnlyList<FoundServer>> onChange) => _onChange = onChange;

    public void Start() => _ = Task.Run(LoopAsync);

    private async Task LoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            try
            {
                var hosts = await ZeroconfResolver.ResolveAsync("_commander._tcp.local.", TimeSpan.FromSeconds(3), 1, 100, null, _cts.Token).ConfigureAwait(false);
                var found = new List<FoundServer>();
                foreach (var host in hosts)
                    foreach (var service in host.Services.Values)
                    {
                        var txt = new Dictionary<string, string>();
                        foreach (var props in service.Properties)
                            foreach (var kv in props) txt[kv.Key] = kv.Value;
                        if (!txt.ContainsKey("port")) txt["port"] = service.Port.ToString();
                        if (!txt.ContainsKey("ip") && !string.IsNullOrEmpty(host.IPAddress)) txt["ip"] = host.IPAddress;
                        var f = FoundServer.FromTxt(txt, host.DisplayName);
                        if (f is not null && !found.Any(x => x.Url == f.Url)) found.Add(f);
                    }
                if (!found.Select(f => f.Url).SequenceEqual(_last.Select(f => f.Url)))
                {
                    _last = found;
                    _onChange(found);
                }
            }
            catch (OperationCanceledException) { return; }
            catch { /* 방화벽·네트워크 문제: 목록만 비어 있을 뿐 앱은 계속 쓸 수 있다 */ }
            try { await Task.Delay(TimeSpan.FromSeconds(5), _cts.Token).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
        }
    }

    public void Dispose() => _cts.Cancel();
}
