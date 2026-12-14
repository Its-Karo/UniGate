using System.Collections.Concurrent;
using System.Net.NetworkInformation;
using UniGate.Network;
using UniGate.Security;

namespace UniGate.Core;

public class UniGateEngine
{
    private readonly CaptivePortalClient _captive;
    private readonly UserPortalClient _portal = new();
    private readonly EncryptedAccountStorage _storage;

    private readonly List<Account> _accounts = new();
    private readonly ConcurrentQueue<Action> _jobs = new();
    private readonly AutoResetEvent _wake = new(false);
    private readonly List<string> _events = new();

    private volatile Account? _active;
    private DateTime _lastBeat = DateTime.MinValue;
    private DateTime _connectedAt = DateTime.MinValue;
    private volatile bool _reloginRequired;
    private int _thresholdMB = 300;
    private volatile bool _running = true;

    private readonly string _logFile;
    private readonly SynchronizationContext? _uiContext;

    public event Action? StateChanged;
    public event Action<string, bool>? NotificationRequested;

    private volatile string? _operation;
    private volatile string? _problem;
    private bool _lowWarning;
    public string? Operation => _operation;
    public string? Problem => _problem;
    public bool Manual { get; private set; }
    public Account? ActiveAccount => _active;
    public DateTime ConnectedAt => _connectedAt;
    public int ThresholdMB
    {
        get => _thresholdMB;
        set
        {
            _thresholdMB = Math.Clamp(value, 50, 3000);
            Save();
            StateChanged?.Invoke();
        }
    }

    public UniGateEngine(SynchronizationContext? uiContext, string? customDir = null)
        : this(uiContext, customDir, new CaptivePortalClient())
    {
        NetworkChange.NetworkAddressChanged += OnNetworkChanged;
        new Thread(WorkerLoop) { IsBackground = true, Name = "UniGate.Worker" }.Start();
    }

    internal UniGateEngine(SynchronizationContext? uiContext, string? customDir, CaptivePortalClient captive)
    {
        _captive = captive;
        _uiContext = uiContext;
        _storage = new EncryptedAccountStorage(customDir);
        string dir = customDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UniGate");
        _logFile = Path.Combine(dir, "log.txt");

        var (savedAccounts, savedThreshold) = _storage.Load();
        _accounts.AddRange(savedAccounts);
        _thresholdMB = savedThreshold;
    }

    private void OnNetworkChanged(object? sender, EventArgs e)
    {
        _reloginRequired = true;
        _wake.Set();
    }

    public void Run(string label, Action action)
    {
        if (Interlocked.CompareExchange(ref _operation, label, null) != null) return;
        TriggerStateChanged();
        Enqueue(() =>
        {
            try { action(); }
            catch (Exception) { AddNotification("Operation failed. Please retry.", true); }
            finally
            {
                _operation = null;
                TriggerStateChanged();
            }
        });
    }

    private void Enqueue(Action action)
    {
        _jobs.Enqueue(action);
        _wake.Set();
    }

    public void Stop()
    {
        NetworkChange.NetworkAddressChanged -= OnNetworkChanged;
        _running = false;
        _wake.Set();
    }

    public Account[] GetAccountsSnapshot()
    {
        lock (_accounts) return _accounts.ToArray();
    }

    public string[] GetEventsSnapshot()
    {
        lock (_events) return _events.ToArray();
    }

    public void AddOrUpdateAccount(string user, string pass)
    {
        lock (_accounts)
        {
            var acc = _accounts.FirstOrDefault(a => string.Equals(a.User, user, StringComparison.OrdinalIgnoreCase));
            if (acc == null)
            {
                acc = new Account { User = user };
                _accounts.Add(acc);
            }
            acc.Pass = pass;
            acc.Token = null;
            acc.FailedUntil = DateTime.MinValue;
            Save();
            Enqueue(() => _portal.FetchQuotaAsync(acc, LogMessage).GetAwaiter().GetResult());
        }
        TriggerStateChanged();
    }

    public bool RemoveAccount(Account account)
    {
        if (account == _active) return false;
        lock (_accounts)
        {
            _accounts.Remove(account);
            Save();
        }
        TriggerStateChanged();
        return true;
    }

    private void Save()
    {
        lock (_accounts)
        {
            try { _storage.Save(_accounts, _thresholdMB); }
            catch (IOException) { AddNotification("Changes only saved in memory", true); }
        }
    }

    public void VerifyAccount(string user, string pass, Action<bool, string> callback)
    {
        Enqueue(() =>
        {
            var testAcc = new Account { User = user, Pass = pass };
            bool ok = _portal.FetchQuotaAsync(testAcc, LogMessage).GetAwaiter().GetResult();
            string info = ok
                ? $"{QuotaParser.FormatSize(testAcc.RemainingMB)} left of {QuotaParser.FormatSize(testAcc.QuotaMB)}"
                : testAcc.Status;

            PostToUi(() => callback(ok, info));
        });
    }

    public void SmartConnect()
    {
        Manual = false;
        var cur = _active;
        if (cur != null)
        {
            _portal.FetchQuotaAsync(cur, LogMessage).GetAwaiter().GetResult();
        }

        var best = FindBestAccount(null);
        if (best == null)
        {
            string issue = GetAccountsSnapshot().Any(a => a.QuotaError)
                ? "Quota check failed" : "No eligible account";
            if (cur == null) _problem = issue;
            AddNotification(issue, true);
            return;
        }

        if (best == cur)
        {
            AddNotification($"Already on best account: {cur.User}", false);
            return;
        }

        Switch(best, "smart connect");
    }

    public void Disconnect()
    {
        var cur = _active;
        if (cur == null) return;
        bool confirmed = _captive.LogoutAsync(cur).GetAwaiter().GetResult();
        _active = null;
        Manual = false;
        _problem = confirmed ? null : "Logout unconfirmed";
        AddNotification(_problem ?? "Disconnected", !confirmed);
        TriggerStateChanged();
    }

    public void RefreshAll()
    {
        int failed = 0;
        foreach (var acc in GetAccountsSnapshot())
        {
            if (!_portal.FetchQuotaAsync(acc, LogMessage).GetAwaiter().GetResult()) failed++;
            TriggerStateChanged();
        }
        AddNotification(failed == 0 ? "Quotas updated" : $"Quota unavailable for {failed} account(s)", failed > 0);
        TriggerStateChanged();
    }

    public bool Switch(Account to, string reason)
    {
        var from = _active;
        _problem = "Connecting…";
        TriggerStateChanged();

        if (from != null && from != to && !_captive.LogoutAsync(from).GetAwaiter().GetResult())
        {
            _active = null;
            _problem = "Logout unconfirmed";
            AddNotification("Switch stopped · Logout unconfirmed", true);
            TriggerStateChanged();
            return false;
        }

        if (from != null && from != to)
        {
            _active = null;
            TriggerStateChanged();
        }

        var (success, msg) = _captive.LoginAsync(to).GetAwaiter().GetResult();
        if (success)
        {
            if (reason != "reconnect") Manual = reason == "manual";
            _problem = null;
            _lowWarning = false;
            to.FailedUntil = DateTime.MinValue;
            if (from != to) _connectedAt = DateTime.Now;
            _active = to;
            _lastBeat = DateTime.Now;
            to.Checked = DateTime.MinValue;
            to.RateMBps = from?.RateMBps ?? 0;

            AddNotification(from != null && from != to ? $"Switched to {to.User}" : $"Connected to {to.User}", true);
            TriggerStateChanged();
            return true;
        }

        if (msg == "Login rejected") to.FailedUntil = DateTime.Now.AddMinutes(GatewayEndpoints.FailedCooldownMin);
        to.Status = msg ?? "gateway unreachable";
        _problem = msg ?? "Gateway unreachable";
        AddNotification(_problem, true);

        if (from != null && from != to)
        {
            var (relogSuccess, _) = _captive.LoginAsync(from).GetAwaiter().GetResult();
            if (relogSuccess)
            {
                _active = from;
                _problem = null;
                _lastBeat = DateTime.Now;
                AddNotification($"Restored {from.User}", true);
            }
            else
            {
                _active = null;
            }
        }
        else
        {
            _active = null;
        }

        TriggerStateChanged();
        return false;
    }

    private Account? FindBestAccount(Account? exclude)
    {
        var now = DateTime.Now;
        var candidates = GetAccountsSnapshot()
            .Where(a => a != exclude && a.FailedUntil < now)
            .ToList();

        foreach (var a in candidates)
        {
            if (a.QuotaError || a.RemainingMB < 0 || (now - a.Checked).TotalMinutes > GatewayEndpoints.OtherCheckIntervalMin * 2)
            {
                _portal.FetchQuotaAsync(a, LogMessage).GetAwaiter().GetResult();
            }
        }

        return candidates
            .Where(a => !a.QuotaError && a.RemainingMB > _thresholdMB * 1.5)
            .OrderByDescending(a => a.RemainingMB)
            .FirstOrDefault();
    }

    private bool SwitchToBestAccount(Account from, string reason)
    {
        for (int i = 0; i < 10; i++)
        {
            var target = FindBestAccount(from);
            if (target == null) return false;
            if (Switch(target, reason)) return true;
            if (target.FailedUntil <= DateTime.Now) return false;
        }
        return false;
    }

    private void WorkerLoop()
    {
        while (_running)
        {
            while (_jobs.TryDequeue(out var job))
            {
                try { job(); }
                catch (Exception ex) { LogMessage($"Job error: {ex.Message}"); }
            }

            try { PeriodicStep(); }
            catch (Exception ex) { LogMessage($"Periodic error: {ex.Message}"); }

            TriggerStateChanged();
            _wake.WaitOne(3000);
        }
    }

    private void PeriodicStep()
    {
        var now = DateTime.Now;
        var cur = _active;

        if (cur != null)
        {
            if (_reloginRequired || (now - _lastBeat).TotalSeconds >= GatewayEndpoints.HeartbeatIntervalSec)
            {
                _reloginRequired = false;
                _lastBeat = now;
                string? ack = _captive.SendHeartbeatAsync(cur).GetAwaiter().GetResult();
                if (ack != "ack")
                {
                    _active = null;
                    _problem = ack is "nack" or "login_again" ? "Session expired" : "Gateway unreachable";
                    AddNotification(_problem + ". Reconnecting…", true);
                    TriggerStateChanged();
                    if (!Switch(cur, "reconnect") && !Manual && cur.Status == "Login rejected")
                        SwitchToBestAccount(cur, "session expired");
                    return;
                }
            }

            if ((now - cur.Checked).TotalSeconds >= GatewayEndpoints.ActiveCheckIntervalSec)
            {
                bool wasStale = cur.QuotaError;
                if (_portal.FetchQuotaAsync(cur, LogMessage).GetAwaiter().GetResult())
                    CheckLowQuota(cur);
                if (cur.QuotaError != wasStale)
                    AddNotification(cur.QuotaError ? "Quota unavailable" : "Quota restored", cur.QuotaError);
            }
        }

        foreach (var acc in GetAccountsSnapshot())
        {
            if (acc != _active && (now - acc.Checked).TotalMinutes >= GatewayEndpoints.OtherCheckIntervalMin)
            {
                _portal.FetchQuotaAsync(acc, LogMessage).GetAwaiter().GetResult();
                break;
            }
        }
    }

    internal void CheckLowQuota(Account cur)
    {
        if (double.IsInfinity(cur.RemainingMB)) return;
        double margin = _thresholdMB + cur.RateMBps * GatewayEndpoints.SafetyMarginSec;
        if (cur.RemainingMB > margin)
        {
            _lowWarning = false;
            return;
        }

        if (Manual)
        {
            if (!_lowWarning) AddNotification("Low quota · Manual mode", true);
            _lowWarning = true;
            return;
        }

        if (!SwitchToBestAccount(cur, $"quota low ({QuotaParser.FormatSize(cur.RemainingMB)} left)"))
        {
            if (!_lowWarning) AddNotification("Low quota · No backup ready", true);
            _lowWarning = true;
        }
    }

    private void AddNotification(string text, bool balloon)
    {
        LogMessage(text);
        lock (_events)
        {
            _events.Insert(0, $"{DateTime.Now:HH:mm:ss}\t{text}");
            if (_events.Count > 10) _events.RemoveAt(10);
        }

        PostToUi(() => NotificationRequested?.Invoke(text, balloon));
    }

    private void LogMessage(string text)
    {
        try
        {
            string? dir = Path.GetDirectoryName(_logFile);
            if (dir != null) Directory.CreateDirectory(dir);

            if (File.Exists(_logFile) && new FileInfo(_logFile).Length > 512 * 1024)
            {
                File.Delete(_logFile);
            }

            File.AppendAllText(_logFile, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {text}{Environment.NewLine}");
        }
        catch { }
    }

    private void PostToUi(Action action)
    {
        if (_uiContext != null)
        {
            _uiContext.Post(_ => action(), null);
        }
        else
        {
            action();
        }
    }

    private void TriggerStateChanged()
    {
        PostToUi(() => StateChanged?.Invoke());
    }
}
