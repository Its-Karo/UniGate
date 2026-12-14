using System.Net;

namespace UniGate.Core;

public class Account
{
    public string User { get; set; } = string.Empty;
    public string Pass { get; set; } = string.Empty;

    public double RemainingMB { get; set; } = -1;
    public double QuotaMB { get; set; } = -1;

    public double RateMBps { get; set; }
    public DateTime Checked { get; set; } = DateTime.MinValue;
    public DateTime FailedUntil { get; set; } = DateTime.MinValue;
    public DateTime LastReadAt { get; set; } = DateTime.MinValue;
    public string Status { get; set; } = string.Empty;

    public CookieContainer Jar { get; set; } = new();
    public string? Token { get; set; }

    public bool QuotaError { get; set; }
    public bool IsUsable(DateTime now) => !QuotaError && RemainingMB >= 0 && FailedUntil < now;

    public bool IsLow(int thresholdMB) =>
        RemainingMB >= 0 && !double.IsInfinity(RemainingMB) && RemainingMB <= thresholdMB * 1.5;

    public void ResetSession()
    {
        Jar = new CookieContainer();
        Token = null;
    }
}
