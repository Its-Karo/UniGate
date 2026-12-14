using UniGate.Core;
using UniGate.Network;
using Xunit;

namespace UniGate.Tests;

public class ManualConnectionTests
{
    private class Gateway : HttpMessageHandler
    {
        public List<string> Calls { get; } = new();
        public bool ConfirmLogout { get; set; } = true;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            string body = await request.Content!.ReadAsStringAsync(token);
            string user = body.Split('&').Single(part => part.StartsWith("username="))[9..];
            string path = request.RequestUri!.AbsolutePath;
            Calls.Add($"{path} {user}");
            string status = path == "/login.xml" ? "LIVE" : ConfirmLogout ? "LOGIN" : "UNKNOWN";
            return new HttpResponseMessage { Content = new StringContent($"<status>{status}</status>") };
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ManualSwitchRequiresLogoutAndHonorsSelection(bool confirm)
    {
        var gateway = new Gateway { ConfirmLogout = confirm };
        using var http = new HttpClient(gateway) { BaseAddress = new Uri("https://example.invalid/") };
        string dir = Directory.CreateTempSubdirectory().FullName;
        try
        {
            var engine = new UniGateEngine(null, dir, new CaptivePortalClient(http));
            var first = new Account { User = "first", RemainingMB = 5000 };
            var selected = new Account { User = "selected", RemainingMB = 10 };
            Assert.True(engine.Switch(first, "smart connect"));
            Assert.Equal(confirm, engine.Switch(selected, "manual"));
            if (confirm)
            {
                engine.CheckLowQuota(selected);
                Assert.True(engine.Manual);
                Assert.Same(selected, engine.ActiveAccount);
                Assert.Equal(new[] { "/login.xml first", "/logout.xml first", "/login.xml selected" }, gateway.Calls);
            }
            else
            {
                Assert.Null(engine.ActiveAccount);
                Assert.Equal("Logout unconfirmed", engine.Problem);
                Assert.Equal(2, gateway.Calls.Count);
            }
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
