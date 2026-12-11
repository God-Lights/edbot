using System.Net;
using System.Text;
using Commander.Core;
using Xunit;

public class AuthTests
{
    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _f;
        public int Calls;
        public FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> f) => _f = f;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) { Calls++; return Task.FromResult(_f(request)); }
    }

    private static HttpResponseMessage Json(HttpStatusCode code, string body) => new(code) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    [Fact]
    public async Task WaitsThroughTransientErrorsThenApproves()
    {
        var n = 0;
        var handler = new FakeHandler(_ =>
        {
            n++;
            return n switch
            {
                1 => Json(HttpStatusCode.Accepted, "{}"),
                2 => throw new HttpRequestException("The network connection was lost"),
                3 => Json(HttpStatusCode.ServiceUnavailable, "{}"),
                _ => Json(HttpStatusCode.OK, "{\"token\":\"TOK\",\"user\":{\"id\":\"u\",\"username\":\"n\",\"nickname\":\"닉\",\"emailVerified\":true}}"),
            };
        });
        var auth = new AuthClient("http://x", new HttpClient(handler));
        var r = await auth.WaitForApprovalAsync("L", TimeSpan.FromMinutes(5), delay: (_, _) => Task.CompletedTask);
        var ok = Assert.IsType<AuthClient.LoginPoll.Approved>(r);
        Assert.Equal("TOK", ok.Token);
        Assert.Equal("닉", ok.User.Nickname);
        Assert.Equal(4, handler.Calls);
    }

    [Fact]
    public async Task GivesUpAfterTooManyConsecutiveFailures()
    {
        var auth = new AuthClient("http://x", new HttpClient(new FakeHandler(_ => throw new HttpRequestException("down"))));
        await Assert.ThrowsAsync<HttpRequestException>(() => auth.WaitForApprovalAsync("L", TimeSpan.FromMinutes(5), maxFailures: 3, delay: (_, _) => Task.CompletedTask));
    }

    [Fact]
    public async Task ExpiredWhenNotFound()
    {
        var auth = new AuthClient("http://x", new HttpClient(new FakeHandler(_ => Json(HttpStatusCode.NotFound, "{}"))));
        var r = await auth.WaitForApprovalAsync("L", TimeSpan.FromMinutes(1), delay: (_, _) => Task.CompletedTask);
        Assert.IsType<AuthClient.LoginPoll.Expired>(r);
    }

    [Fact]
    public async Task StartReportsServerReason()
    {
        var auth = new AuthClient("http://x", new HttpClient(new FakeHandler(_ => Json(HttpStatusCode.BadGateway, "{\"message\":\"공식 서버에 연결할 수 없어요\",\"detail\":\"timeout\"}"))));
        var e = await Assert.ThrowsAsync<AuthClient.LoginStartException>(() => auth.StartAsync());
        Assert.Contains("공식 서버", e.Message);
    }

    [Fact]
    public async Task MeReturnsNullOn401AndSendsBearer()
    {
        string? header = null;
        var handler = new FakeHandler(req => { header = req.Headers.Authorization?.ToString(); return Json(HttpStatusCode.Unauthorized, "{}"); });
        Assert.Null(await new AuthClient("http://x", new HttpClient(handler)).MeAsync("abc"));
        Assert.Equal("Bearer abc", header);
    }
}
