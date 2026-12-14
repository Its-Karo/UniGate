using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using UniGate.Core;

namespace UniGate.Network;

public class UserPortalClient
{
    private static readonly Regex TokenRegex = new(@"c\$rFt0k3n\s*=\s*'([^']+)'", RegexOptions.Compiled);
    private static readonly Regex StatusRegex = new(@"""status""\s*:\s*""?(-?\d+)", RegexOptions.Compiled);

    private static long CurrentTimestampMs() => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    private HttpClient CreateClient(CookieContainer cookieContainer, string? csrfToken = null, bool isAjax = false)
    {
        var handler = new SocketsHttpHandler
        {
            UseProxy = false,
            CookieContainer = cookieContainer,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2),
            AllowAutoRedirect = false
        };

        var client = new HttpClient(handler)
        {
            BaseAddress = new Uri(GatewayEndpoints.UserPortalBaseUrl),
            Timeout = TimeSpan.FromMilliseconds(GatewayEndpoints.HttpTimeoutMs)
        };

        client.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        client.DefaultRequestHeaders.Referrer = new Uri(GatewayEndpoints.UserPortalBaseUrl + GatewayEndpoints.UserPortalIndexPath);

        if (isAjax)
        {
            client.DefaultRequestHeaders.Add("X-Requested-With", "XMLHttpRequest");
        }

        if (!string.IsNullOrEmpty(csrfToken))
        {
            client.DefaultRequestHeaders.Add("X-CSRF-Token", csrfToken);
        }

        return client;
    }

    public async Task<bool> FetchQuotaAsync(Account account, Action<string>? logAction = null)
    {
        account.Checked = DateTime.Now;
        account.QuotaError = true;
        try
        {
            if (!string.IsNullOrEmpty(account.Token))
            {
                using var quickClient = CreateClient(account.Jar, account.Token, isAjax: true);
                string statusUrl = $"{GatewayEndpoints.UserPortalStatusPath}?popup=0&t={CurrentTimestampMs()}";
                using var resp = await quickClient.GetAsync(statusUrl);
                if (resp.IsSuccessStatusCode)
                {
                    string html = await resp.Content.ReadAsStringAsync();
                    if (ApplyQuotaHtml(account, html))
                    {
                        return true;
                    }
                }
            }

            account.ResetSession();

            string jsonPayload = System.Text.Json.JsonSerializer.Serialize(new
            {
                username = account.User, password = account.Pass, languageid = "1"
            });
            string formBody = $"mode=451&json={Uri.EscapeDataString(jsonPayload)}&__RequestType=ajax&t={CurrentTimestampMs()}";

            using var authClient = CreateClient(account.Jar, isAjax: true);
            using var authContent = new StringContent(formBody, Encoding.UTF8, "application/x-www-form-urlencoded");

            using var authResp = await authClient.PostAsync(GatewayEndpoints.UserPortalController, authContent);
            authResp.EnsureSuccessStatusCode();
            string authResult = await authResp.Content.ReadAsStringAsync();

            var statusMatch = StatusRegex.Match(authResult);
            if (!statusMatch.Success || statusMatch.Groups[1].Value != "200")
            {
                account.Status = statusMatch.Success ? "Portal login rejected" : "Invalid portal reply";
                logAction?.Invoke("Quota login failed");
                return false;
            }

            using var indexClient = CreateClient(account.Jar, isAjax: false);
            using var indexResp = await indexClient.GetAsync(GatewayEndpoints.UserPortalIndexPath);
            indexResp.EnsureSuccessStatusCode();
            string indexHtml = await indexResp.Content.ReadAsStringAsync();

            var tokMatch = TokenRegex.Match(indexHtml);
            if (!tokMatch.Success)
            {
                account.Status = "portal: no token";
                logAction?.Invoke($"{account.User}: {account.Status}");
                return false;
            }

            account.Token = tokMatch.Groups[1].Value;

            using var dataClient = CreateClient(account.Jar, account.Token, isAjax: true);
            string dataUrl = $"{GatewayEndpoints.UserPortalStatusPath}?popup=0&t={CurrentTimestampMs()}";
            using var dataResp = await dataClient.GetAsync(dataUrl);
            dataResp.EnsureSuccessStatusCode();
            string statusHtml = await dataResp.Content.ReadAsStringAsync();

            if (ApplyQuotaHtml(account, statusHtml))
            {
                return true;
            }

            account.Status = "portal: quota not found";
            logAction?.Invoke($"{account.User}: {account.Status}");
            return false;
        }
        catch (Exception ex)
        {
            account.Status = ex switch
            {
                TaskCanceledException => "Portal timed out",
                HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError } => "TLS check failed",
                _ => "Portal unavailable"
            };
            logAction?.Invoke($"{account.User}: portal error: {ex.Message}");
            return false;
        }
    }

    private static bool ApplyQuotaHtml(Account account, string html)
    {
        if (!QuotaParser.ParseQuota(html, out double quota, out double rem))
        {
            return false;
        }

        var now = DateTime.Now;
        if (double.IsFinite(account.RemainingMB) && account.RemainingMB >= 0 && account.RemainingMB >= rem && account.LastReadAt > now.AddMinutes(-2))
        {
            double elapsedSec = (now - account.LastReadAt).TotalSeconds;
            if (elapsedSec > 1.0)
            {
                double currentRate = (account.RemainingMB - rem) / elapsedSec;
                account.RateMBps = account.RateMBps * 0.5 + currentRate * 0.5;
            }
        }

        account.QuotaError = false;
        account.Status = "";
        account.LastReadAt = now;
        account.QuotaMB = quota;
        account.RemainingMB = rem;
        return true;
    }
}
