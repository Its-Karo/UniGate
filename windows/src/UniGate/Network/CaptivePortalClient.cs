using System.Net;
using System.Text;
using UniGate.Core;

namespace UniGate.Network;

public class CaptivePortalClient
{
    private readonly HttpClient _httpClient;

    internal CaptivePortalClient(HttpClient client) => _httpClient = client;

    public CaptivePortalClient()
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AllowAutoRedirect = false
        };

        _httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri(GatewayEndpoints.CaptiveBaseUrl),
            Timeout = TimeSpan.FromMilliseconds(GatewayEndpoints.HttpTimeoutMs)
        };
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
    }

    private static long CurrentTimestampMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    public async Task<(bool success, string? message)> LoginAsync(Account account)
    {
        try
        {
            var content = new StringContent(
                $"mode=191&username={Uri.EscapeDataString(account.User)}&password={Uri.EscapeDataString(account.Pass)}&a={CurrentTimestampMs()}&producttype=0",
                Encoding.UTF8,
                "application/x-www-form-urlencoded"
            );

            using var resp = await _httpClient.PostAsync(GatewayEndpoints.CaptiveLoginPath, content);
            resp.EnsureSuccessStatusCode();
            string xml = await resp.Content.ReadAsStringAsync();

            string status = QuotaParser.ExtractXmlTag(xml, "status");
            string message = QuotaParser.ExtractXmlTag(xml, "message");

            if (status == "LIVE")
            {
                account.Status = "connected";
                return (true, null);
            }

            account.Status = string.IsNullOrEmpty(status) ? "Invalid gateway reply" : "Login rejected";
            return (false, account.Status);
        }
        catch (TaskCanceledException) { return (false, "Gateway timed out"); }
        catch (HttpRequestException ex) when (ex.StatusCode != null) { return (false, $"Gateway HTTP {(int)ex.StatusCode}"); }
        catch (HttpRequestException ex) when (ex.HttpRequestError == HttpRequestError.SecureConnectionError) { return (false, "TLS check failed"); }
        catch
        {
            return (false, null);
        }
    }

    public async Task<string?> SendHeartbeatAsync(Account account)
    {
        try
        {
            string url = $"{GatewayEndpoints.CaptiveHeartbeatPath}?mode=192&username={Uri.EscapeDataString(account.User.ToLowerInvariant())}&a={CurrentTimestampMs()}&producttype=0";
            using var resp = await _httpClient.GetAsync(url);
            resp.EnsureSuccessStatusCode();
            string xml = await resp.Content.ReadAsStringAsync();
            return QuotaParser.ExtractXmlTag(xml, "ack");
        }
        catch
        {
            return null;
        }
    }

    public async Task<bool> LogoutAsync(Account account)
    {
        try
        {
            var content = new StringContent(
                $"mode=193&username={Uri.EscapeDataString(account.User)}&a={CurrentTimestampMs()}&producttype=0",
                Encoding.UTF8,
                "application/x-www-form-urlencoded"
            );

            using var resp = await _httpClient.PostAsync(GatewayEndpoints.CaptiveLogoutPath, content);
            resp.EnsureSuccessStatusCode();
            account.Status = "";
            return QuotaParser.ExtractXmlTag(await resp.Content.ReadAsStringAsync(), "status") == "LOGIN";
        }
        catch
        {
            return false;
        }
    }
}
