// UniGate: tray app for the Sophos captive portal at gate1.urmia.ac.ir.
// - Logs in (8090/login.xml) and keeps the session alive (8090/live heartbeat).
// - Reads each account's remaining monthly download quota from the user portal (8450).
// - Smart connect: uses the account with the most quota and switches to another one
//   before the current one runs out.
// Build: csc /target:winexe /r:System.Security.dll /out:UniGate.exe UniGate.cs
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

class Account
{
    public string User, Pass;
    public double RemainingMB = -1, QuotaMB = -1;   // -1 = unknown, Infinity = unlimited
    public double RateMBps;                          // download speed estimated from quota readings
    public DateTime Checked = DateTime.MinValue, FailedUntil = DateTime.MinValue, LastReadAt = DateTime.MinValue;
    public string Status = "";
    public CookieContainer Jar = new CookieContainer();
    public string Token;                             // user portal CSRF token
}

static class UniGate
{
    const string Captive = "https://gate1.urmia.ac.ir:8090/";
    const string Portal = "https://gate1.urmia.ac.ir:8450/userportal/";
    const int ActiveCheckSec = 15;     // quota poll for the connected account
    const int OtherCheckMin = 10;      // quota poll for the other accounts
    const int HeartbeatSec = 120;      // portal page uses 180
    const int SafetySec = 45;          // switch when less than this many seconds of download are left above the threshold

    static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UniGate");
    static readonly string AccFile = Path.Combine(Dir, "accounts.bin");
    static readonly string LogFile = Path.Combine(Dir, "log.txt");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    static readonly List<Account> accounts = new List<Account>();
    static int thresholdMB = 300;
    static volatile Account active;
    static DateTime lastBeat;
    static volatile bool relogin;
    static DateTime connectedAt;
    static readonly List<string> events = new List<string>();   // newest first, "HH:mm:ss\ttext"

    static readonly ConcurrentQueue<Action> jobs = new ConcurrentQueue<Action>();
    static readonly AutoResetEvent wake = new AutoResetEvent(false);
    static SynchronizationContext ui;
    static NotifyIcon tray;
    static MainForm form;
    static bool exiting;

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest") return SelfTest();
        bool first;
        using (new Mutex(true, "UniGate_single_instance", out first))
        {
            if (!first) return 0;
            SetProcessDPIAware();                                              // crisp text; MainForm scales its drawing itself
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
            ServicePointManager.Expect100Continue = false;                     // saves a round trip per POST (faster switch)
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            ui = new WindowsFormsSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(ui);

            Load();
            form = new MainForm();
            var menu = new ContextMenuStrip { Renderer = new ToolStripProfessionalRenderer(new DarkMenuColors()), ForeColor = Theme.Text };
            menu.Items.Add("Open", null, (s, e) => ShowForm());
            menu.Items.Add("Smart connect", null, (s, e) => Do(SmartConnect));
            menu.Items.Add("Disconnect", null, (s, e) => Do(Disconnect));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("Exit", null, (s, e) => Exit());
            tray = new NotifyIcon { ContextMenuStrip = menu, Visible = true, Icon = Dot(Color.Gray), Text = "UniGate" };
            tray.DoubleClick += (s, e) => ShowForm();

            NetworkChange.NetworkAddressChanged += (s, e) => { relogin = true; wake.Set(); };
            new Thread(Worker) { IsBackground = true }.Start();

            if (accounts.Count == 0) ShowForm();
            else Do(SmartConnect);
            Application.Run();
            tray.Visible = false;
        }
        return 0;
    }

    static void ShowForm() { form.Show(); form.WindowState = FormWindowState.Normal; form.Activate(); Render(); }
    static void Exit() { exiting = true; tray.Visible = false; Application.Exit(); }
    public static bool Exiting { get { return exiting; } }
    public static DateTime ConnectedAt { get { return connectedAt; } }
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

    // ---------------- worker: all network calls run here, one at a time ----------------

    public static void Do(Action a) { jobs.Enqueue(a); wake.Set(); }

    static void Worker()
    {
        while (true)
        {
            Action a;
            while (jobs.TryDequeue(out a)) Safe(a);
            Safe(Periodic);
            Render();
            wake.WaitOne(3000);
        }
    }

    static void Safe(Action a)
    {
        try { a(); }
        catch (Exception ex) { Log("Error: " + ex.Message); }
    }

    static Account[] Snapshot() { lock (accounts) return accounts.ToArray(); }

    static void Periodic()
    {
        var now = DateTime.Now;
        var cur = active;
        if (cur != null)
        {
            if (relogin)
            {
                relogin = false;
                string msg;
                if (CaptiveLogin(cur, out msg)) lastBeat = now;
                else if (msg != null) { Log(cur.User + ": " + msg); SwitchBest(cur, "re-login failed"); }
                cur = active;
            }
            if (cur != null && (now - cur.Checked).TotalSeconds >= ActiveCheckSec && FetchQuota(cur)) CheckLow(cur);
            cur = active;
            if (cur != null && (now - lastBeat).TotalSeconds >= HeartbeatSec)
            {
                lastBeat = now;
                string ack = Heartbeat(cur);
                if (ack == "nack" || ack == "login_again")
                {
                    Log(cur.User + ": session dropped by gateway, logging in again");
                    string msg;
                    if (!CaptiveLogin(cur, out msg)) SwitchBest(cur, msg);
                }
            }
        }
        // Keep the other accounts' numbers fresh so a switch never has to wait for them (one per tick).
        foreach (var a in Snapshot())
            if (a != active && (now - a.Checked).TotalMinutes >= OtherCheckMin) { FetchQuota(a); break; }
    }

    static void CheckLow(Account cur)
    {
        if (double.IsInfinity(cur.RemainingMB)) return;
        double margin = thresholdMB + cur.RateMBps * SafetySec;
        if (cur.RemainingMB > margin) return;
        if (!SwitchBest(cur, "quota low (" + Fmt(cur.RemainingMB) + " left)"))
            Note("All accounts are low on quota!", true);
    }

    // Best account to switch to: most remaining quota, comfortably above the threshold.
    static Account Best(Account exclude)
    {
        var now = DateTime.Now;
        var c = Snapshot().Where(a => a != exclude && a.FailedUntil < now).ToList();
        foreach (var a in c) if (a.RemainingMB < 0 || (now - a.Checked).TotalMinutes > OtherCheckMin * 2) FetchQuota(a);
        return c.Where(a => a.RemainingMB > thresholdMB * 1.5).OrderByDescending(a => a.RemainingMB).FirstOrDefault();
    }

    static bool SwitchBest(Account from, string reason)
    {
        for (int i = 0; i < 10; i++)
        {
            var to = Best(from);
            if (to == null) return false;
            if (Switch(to, reason)) return true;
        }
        return false;
    }

    // Logout + login are two short LAN requests (~100 ms total), so the gap is not noticeable.
    public static bool Switch(Account to, string reason)
    {
        var from = active;
        var sw = Stopwatch.StartNew();
        if (from != null && from != to) CaptiveLogout(from);
        string msg;
        if (CaptiveLogin(to, out msg))
        {
            if (from != to) connectedAt = DateTime.Now;
            active = to;
            lastBeat = DateTime.Now;
            to.Checked = DateTime.MinValue; // poll its quota right away
            to.RateMBps = from != null ? from.RateMBps : 0;
            Note((from != null && from != to ? "Switched to " : "Connected: ") + to.User + " (" + sw.ElapsedMilliseconds + " ms) - " + reason, from != null && from != to);
            return true;
        }
        to.FailedUntil = DateTime.Now.AddMinutes(5);
        to.Status = msg ?? "gateway unreachable";
        Note("Login " + to.User + " failed: " + to.Status, false);
        if (from != null && from != to)
        {
            string m2;
            if (CaptiveLogin(from, out m2)) Log("Back on " + from.User);
            else active = null;
        }
        else active = null;
        return false;
    }

    public static void SmartConnect()
    {
        var cur = active;
        if (cur != null) FetchQuota(cur);
        var best = Best(null);
        if (best == null) { Note("No account with enough quota (or gateway unreachable)", true); return; }
        if (best == cur) { Note("Already on best account: " + cur.User, false); return; }
        Switch(best, "smart connect");
    }

    public static void Disconnect()
    {
        var cur = active;
        if (cur == null) return;
        CaptiveLogout(cur);
        active = null;
        Note("Disconnected " + cur.User, false);
    }

    public static void RefreshAll() { foreach (var a in Snapshot()) FetchQuota(a); }

    // Tries the user portal login with a throwaway Account; done(ok, quota text or error) runs on the UI thread.
    public static void CheckAccount(string user, string pass, Action<bool, string> done)
    {
        Do(() =>
        {
            var a = new Account { User = user, Pass = pass };
            bool ok = FetchQuota(a);
            string info = ok ? Fmt(a.RemainingMB) + " left of " + Fmt(a.QuotaMB) : a.Status;
            ui.Post(_ => done(ok, info), null);
        });
    }

    // ---------------- HTTP ----------------

    static long Now() { return (long)(DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds; }

    static string Http(string url, string body, CookieContainer jar, string csrf, bool ajax)
    {
        var req = (HttpWebRequest)WebRequest.Create(url);
        req.Method = body == null ? "GET" : "POST";
        req.Proxy = null;          // talk to the gateway directly, never through a user proxy/VPN
        req.Timeout = req.ReadWriteTimeout = 10000;
        req.UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64)";
        if (jar != null) req.CookieContainer = jar;
        if (ajax) req.Headers["X-Requested-With"] = "XMLHttpRequest";
        if (url.StartsWith(Portal)) req.Referer = Portal + "webpages/myaccount/index.jsp"; // portal's CSRF filter checks it
        if (csrf != null) req.Headers["X-CSRF-Token"] = csrf;
        if (body != null)
        {
            byte[] b = Encoding.UTF8.GetBytes(body);
            req.ContentType = "application/x-www-form-urlencoded";
            req.ContentLength = b.Length;
            using (var s = req.GetRequestStream()) s.Write(b, 0, b.Length);
        }
        using (var resp = req.GetResponse())
        using (var r = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
            return r.ReadToEnd();
    }

    // Values in the captive portal's XML are wrapped in CDATA.
    static string Tag(string xml, string name)
    {
        var m = Regex.Match(xml, "<" + name + @">\s*(?:<!\[CDATA\[)?(.*?)(?:\]\]>)?\s*</" + name + ">", RegexOptions.Singleline);
        return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value) : "";
    }

    // true = logged in. msg null = gateway unreachable.
    static bool CaptiveLogin(Account a, out string msg)
    {
        string xml;
        try
        {
            xml = Http(Captive + "login.xml", "mode=191&username=" + Uri.EscapeDataString(a.User) +
                "&password=" + Uri.EscapeDataString(a.Pass) + "&a=" + Now() + "&producttype=0", null, null, false);
        }
        catch (WebException) { msg = null; return false; }
        msg = Tag(xml, "message");
        if (Tag(xml, "status") == "LIVE") { a.Status = "connected"; return true; }
        if (msg == "") msg = "rejected";
        return false;
    }

    static void CaptiveLogout(Account a)
    {
        try { Http(Captive + "logout.xml", "mode=193&username=" + Uri.EscapeDataString(a.User) + "&a=" + Now() + "&producttype=0", null, null, false); }
        catch (WebException) { }
        a.Status = "";
    }

    static string Heartbeat(Account a)
    {
        try
        {
            return Tag(Http(Captive + "live?mode=192&username=" + Uri.EscapeDataString(a.User.ToLowerInvariant()) +
                "&a=" + Now() + "&producttype=0", null, null, null, false), "ack");
        }
        catch (WebException) { return null; }
    }

    static string Json(string s) { return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

    // User portal: reuse the session if still valid, otherwise log in again.
    // Any portal request without the CSRF token kills the session, so every ajax call sends it.
    static bool FetchQuota(Account a)
    {
        a.Checked = DateTime.Now;
        try
        {
            string statusUrl = Portal + "webpages/myaccount/AccountStatus.jsp?popup=0&t=";
            if (a.Token != null && Parse(a, Http(statusUrl + Now(), null, a.Jar, a.Token, true))) return true;

            a.Jar = new CookieContainer();
            a.Token = null;
            // Same escaping as the portal's own login page (UserPortalLogin.js).
            string json = "{\"username\":" + Json(a.User.Replace("'", "\\'")) +
                          ",\"password\":" + Json(a.Pass.Replace("\\", "\\\\").Replace("'", "\\'")) + ",\"languageid\":\"1\"}";
            string r = Http(Portal + "Controller", "mode=451&json=" + Uri.EscapeDataString(json) + "&__RequestType=ajax&t=" + Now(), a.Jar, null, true);
            var st = Regex.Match(r, "\"status\"\\s*:\\s*\"?(-?\\d+)");
            if (!st.Success || st.Groups[1].Value != "200") { a.Status = "portal login failed (wrong password?)"; Log(a.User + ": portal login response: " + (r.Length > 200 ? r.Substring(0, 200) : r)); return false; }

            var tok = Regex.Match(Http(Portal + "webpages/myaccount/index.jsp", null, a.Jar, null, false), @"c\$rFt0k3n\s*=\s*'([^']+)'");
            if (!tok.Success) { a.Status = "portal: no token"; Log(a.User + ": " + a.Status); return false; }
            a.Token = tok.Groups[1].Value;
            string page = Http(statusUrl + Now(), null, a.Jar, a.Token, true);
            if (Parse(a, page)) return true;
            a.Status = "portal: quota not found";
            Log(a.User + ": " + a.Status + " cookies=" + a.Jar.Count + " page=" + Regex.Replace(page.Length > 300 ? page.Substring(0, 300) : page, @"\s+", " "));
            return false;
        }
        catch (WebException ex) { a.Status = "portal unreachable"; Log(a.User + ": portal error: " + ex.Message); return false; }
    }

    static bool Parse(Account a, string html)
    {
        double quota, rem;
        if (!ParseQuota(html, out quota, out rem)) return false;
        var now = DateTime.Now;
        if (a.RemainingMB >= 0 && a.RemainingMB >= rem && a.LastReadAt > now.AddMinutes(-2))
        {
            double secs = (now - a.LastReadAt).TotalSeconds;
            if (secs > 1) a.RateMBps = a.RateMBps * 0.5 + (a.RemainingMB - rem) / secs * 0.5;
        }
        a.LastReadAt = now;
        a.QuotaMB = quota;
        a.RemainingMB = rem;
        if (a != active) a.Status = "";
        return true;
    }

    // Row "Cycle download network traffic": Allotted | Up to last session | Current session | Total | Remaining
    public static bool ParseQuota(string html, out double quota, out double rem)
    {
        quota = rem = -1;
        int i = html.IndexOf("Language.CycleDownloadedData", StringComparison.Ordinal);
        if (i < 0) return false;
        int end = html.IndexOf("</tr>", i, StringComparison.Ordinal);
        var cells = Regex.Matches(end < 0 ? html.Substring(i) : html.Substring(i, end - i), "<td[^>]*>(.*?)</td>", RegexOptions.Singleline);
        if (cells.Count < 5) return false;
        quota = Size(cells[0].Groups[1].Value);
        rem = Size(cells[4].Groups[1].Value);
        if (double.IsInfinity(rem) && !double.IsInfinity(quota)) rem = quota - Size(cells[3].Groups[1].Value);
        return true;
    }

    static double Size(string cell)
    {
        if (cell.Contains("NAWithDot") || cell.Contains("N.A")) return double.PositiveInfinity; // N.A. = no limit
        var m = Regex.Match(cell, @"(\d[\d.,]*)\s*(?:&nbsp;)?\s*(?:<label id=['""]Language\.(\w+)['""][^>]*>[^<]*</label>|(\w+))?");
        if (!m.Success) return double.PositiveInfinity;
        double v = double.Parse(m.Groups[1].Value.Replace(",", ""), CultureInfo.InvariantCulture);
        string u = (m.Groups[2].Value + m.Groups[3].Value).ToUpperInvariant();
        if (u.StartsWith("GB")) return v * 1024;
        if (u.StartsWith("TB")) return v * 1024 * 1024;
        if (u.StartsWith("KB")) return v / 1024;
        if (u.StartsWith("B")) return v / 1048576;
        return v; // MB
    }

    // ---------------- UI glue ----------------

    public static string Fmt(double mb)
    {
        if (double.IsInfinity(mb)) return "Unlimited";
        if (mb < 0) return "?";
        return mb >= 1024 ? (mb / 1024).ToString("0.00") + " GB" : mb.ToString("0") + " MB";
    }

    static void Note(string text, bool balloon)
    {
        Log(text);
        lock (events) { events.Insert(0, DateTime.Now.ToString("HH:mm:ss") + "\t" + text); if (events.Count > 6) events.RemoveAt(6); }
        if (balloon) ui.Post(_ => tray.ShowBalloonTip(3000, "UniGate", text, ToolTipIcon.Info), null);
    }

    static void Log(string s)
    {
        try
        {
            Directory.CreateDirectory(Dir);
            if (File.Exists(LogFile) && new FileInfo(LogFile).Length > 512 * 1024) File.Delete(LogFile);
            File.AppendAllText(LogFile, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + Environment.NewLine);
        }
        catch { }
    }

    static Color lastColor = Color.Empty;
    static void Render()
    {
        ui.Post(_ =>
        {
            var acc = Snapshot();
            var cur = active;
            double total = 0;
            foreach (var a in acc) if (a.RemainingMB > 0) total += a.RemainingMB;
            string[] ev;
            lock (events) ev = events.ToArray();
            form.Fill(acc, cur, ev);

            var color = cur == null ? Theme.Red : (cur.RemainingMB >= 0 && cur.RemainingMB < thresholdMB * 2 ? Theme.Amber : Theme.Accent);
            if (color != lastColor) { var old = tray.Icon; tray.Icon = Dot(color); old.Dispose(); lastColor = color; }
            string tip = cur == null ? "UniGate - not connected" : "UniGate - " + cur.User + ": " + Fmt(cur.RemainingMB) + " | total " + Fmt(total);
            tray.Text = tip.Length > 63 ? tip.Substring(0, 63) : tip;
        }, null);
    }

    static Icon Dot(Color c)
    {
        using (var bmp = new Bitmap(16, 16))
        {
            using (var g = Graphics.FromImage(bmp))
            using (var b = new SolidBrush(c))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.FillEllipse(b, 1, 1, 14, 14);
            }
            IntPtr h = bmp.GetHicon();
            var icon = (Icon)Icon.FromHandle(h).Clone();
            DestroyIcon(h);
            return icon;
        }
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);

    // ---------------- storage (Windows DPAPI: only this Windows user can decrypt) ----------------

    public static int Threshold { get { return thresholdMB; } set { thresholdMB = value; Save(); } }

    public static void AddAccount(string user, string pass)
    {
        lock (accounts)
        {
            var a = accounts.FirstOrDefault(x => x.User == user);
            if (a == null) { a = new Account { User = user }; accounts.Add(a); }
            a.Pass = pass; a.Token = null; a.FailedUntil = DateTime.MinValue;
            Save();
            Do(() => FetchQuota(a));
        }
    }

    public static bool RemoveAccount(Account a)
    {
        if (a == active) return false;
        lock (accounts) { accounts.Remove(a); Save(); }
        Render();
        return true;
    }

    static void Load()
    {
        try
        {
            string plain;
            string legacy = Path.Combine(Dir, "account.bin"); // single account from the first version
            if (File.Exists(AccFile)) plain = Decrypt(AccFile);
            else if (File.Exists(legacy)) plain = "threshold=300\n" + Decrypt(legacy).Replace("\n", "\t");
            else return;
            foreach (var line in plain.Split('\n'))
            {
                if (line.StartsWith("threshold=")) { int.TryParse(line.Substring(10), out thresholdMB); continue; }
                int t = line.IndexOf('\t');
                if (t > 0) accounts.Add(new Account { User = line.Substring(0, t), Pass = line.Substring(t + 1) });
            }
        }
        catch (Exception ex) { Log("Load failed: " + ex.Message); }
    }

    static string Decrypt(string f) { return Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(f), null, DataProtectionScope.CurrentUser)); }

    static void Save()
    {
        var sb = new StringBuilder("threshold=" + thresholdMB);
        lock (accounts) foreach (var a in accounts) sb.Append('\n').Append(a.User).Append('\t').Append(a.Pass);
        Directory.CreateDirectory(Dir);
        File.WriteAllBytes(AccFile, ProtectedData.Protect(Encoding.UTF8.GetBytes(sb.ToString()), null, DataProtectionScope.CurrentUser));
    }

    public static bool AutoStart
    {
        get { using (var k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("UniGate") != null; }
        set
        {
            using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                if (value) k.SetValue("UniGate", "\"" + Application.ExecutablePath + "\"");
                else k.DeleteValue("UniGate", false);
        }
    }

    // Parser check against the real portal markup: UniGate.exe --selftest (exit code 0 = ok)
    static int SelfTest()
    {
        string row = "<label id='Language.CycleDownloadedData'></label>&nbsp; </td>" +
            " <td class=\"tabletext\" width=\"15%\"> 9000&nbsp;<label id='Language.MB'></label> </td>" +
            " <td class=\"tabletext\" width=\"15%\"> 5722.15&nbsp;<label id='Language.MB'></label> </td>" +
            " <td class=\"tabletext\" width=\"15%\"> 5.86&nbsp;<label id='Language.MB'></label> </td>" +
            " <td class=\"tabletext\" width=\"15%\"> 5728.01&nbsp;<label id='Language.MB'></label> </td>" +
            " <td class=\"tabletext\" width=\"15%\"> 3271.99&nbsp;<label id='Language.MB'></label> </td> </tr>";
        double q, r;
        bool ok = ParseQuota(row, out q, out r) && q == 9000 && r == 3271.99;
        ok &= ParseQuota(row.Replace("3271.99&nbsp;<label id='Language.MB'>", "1.5&nbsp;<label id='Language.GB'>"), out q, out r) && r == 1536;
        ok &= !ParseQuota("<html>login</html>", out q, out r);
        ok &= Size(" <label id='Language.NAWithDot'></label> ") == double.PositiveInfinity;
        return ok ? 0 : 1;
    }
}

// ---------------- UI: dark, owner-drawn ----------------

static class Theme
{
    public static readonly Color Bg = Hex(0x0A0D13), Card = Hex(0x11151E), Border = Hex(0x1C2230), Row = Hex(0x0E1219), RowOn = Hex(0x141A25),
        Track = Hex(0x1A2030), Ghost = Hex(0x151A25), GhostLine = Hex(0x262E3E), Hover = Hex(0x1B2130), Text = Hex(0xE7EBF3),
        Muted = Hex(0x8B95A8), Chip = Hex(0x1A1F2B), ChipText = Hex(0xAEB6C6), Accent = Hex(0x34D3B8), AccentHot = Hex(0x52DCC5), Ink = Hex(0x05201B),
        Amber = Hex(0xF2B546), AmberBg = Hex(0x2A2213), AmberText = Hex(0xF2C46B), Red = Hex(0xF27A6E), RedBg = Hex(0x2A1719), RedText = Hex(0xF4A39A),
        Grey = Hex(0x5E6B82), Field = Hex(0x0C1017);
    public static readonly Color AccentSoft = Color.FromArgb(34, Accent);
    public static Color Hex(int v) { return Color.FromArgb(v >> 16 & 255, v >> 8 & 255, v & 255); }

    static readonly string Sans = Family("Segoe UI"), SansSemi = Family("Segoe UI Semibold");
    static string Family(string name) { try { using (new FontFamily(name)) return name; } catch (ArgumentException) { return null; } }
    // Pixel-unit fonts so MainForm's ScaleTransform handles DPI.
    public static Font Reg(float px) { return new Font(Sans ?? SystemFonts.MessageBoxFont.FontFamily.Name, px, FontStyle.Regular, GraphicsUnit.Pixel); }
    public static Font Semi(float px)
    {
        return SansSemi != null ? new Font(SansSemi, px, FontStyle.Regular, GraphicsUnit.Pixel)
                                : new Font(Sans ?? SystemFonts.MessageBoxFont.FontFamily.Name, px, FontStyle.Bold, GraphicsUnit.Pixel);
    }
    public static Font Pt(float pt, bool semi) { return new Font((semi ? SansSemi : null) ?? Sans ?? SystemFonts.MessageBoxFont.FontFamily.Name, pt); }

    public static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // Stroke icons on a 24-unit grid (same geometry as the design's SVGs).
    public static void Glyph(Graphics g, string name, RectangleF r, Color c, float w)
    {
        var st = g.Save();
        g.TranslateTransform(r.X, r.Y);
        g.ScaleTransform(r.Width / 24f, r.Height / 24f);
        using (var pen = new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            switch (name)
            {
                case "bolt": g.DrawPolygon(pen, new[] { P(13, 2), P(4, 14), P(11, 14), P(10, 22), P(19, 10), P(12, 10) }); break;
                case "power": g.DrawArc(pen, 4, 5, 16, 16, 310, 280); g.DrawLine(pen, 12, 3, 12, 11); break;
                case "refresh": g.DrawArc(pen, 4, 4, 16, 16, 0, 315); g.DrawLines(pen, new[] { P(20, 4), P(20, 8), P(16, 8) }); break;
                case "plus": g.DrawLine(pen, 12, 5, 12, 19); g.DrawLine(pen, 5, 12, 19, 12); break;
                case "trash":
                    g.DrawLine(pen, 4, 7, 20, 7);
                    g.DrawLines(pen, new[] { P(6, 7), P(7, 20), P(17, 20), P(18, 7) });
                    g.DrawLines(pen, new[] { P(9, 7), P(9, 4), P(15, 4), P(15, 7) });
                    g.DrawLine(pen, 10, 11, 10, 16); g.DrawLine(pen, 14, 11, 14, 16);
                    break;
                case "logo":
                    using (var path = Round(new RectangleF(1, 1, 22, 22), 7))
                    using (var b = new SolidBrush(AccentSoft))
                    using (var edge = new Pen(c, 1.5f)) { g.FillPath(b, path); g.DrawPath(edge, path); }
                    g.DrawArc(pen, 5, 10.4f, 14, 14, 224.4f, 91.2f);
                    g.DrawArc(pen, 8.5f, 13.95f, 7, 7, 224.4f, 91.2f);
                    using (var b = new SolidBrush(c)) g.FillEllipse(b, 10.8f, 16.4f, 2.4f, 2.4f);
                    break;
            }
        }
        g.Restore(st);
    }
    static PointF P(float x, float y) { return new PointF(x, y); }

    public static Icon AppIcon()
    {
        var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Round(new RectangleF(1, 1, 30, 30), 9)) using (var b = new SolidBrush(Bg)) g.FillPath(b, path);
            Glyph(g, "logo", new RectangleF(0, 0, 32, 32), Accent, 1.8f);
        }
        return Icon.FromHandle(bmp.GetHicon()); // one per window, lives as long as the app
    }

    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int v, int size);
    // Dark native title bar (Windows 10 2004+) with the window's background as caption color (Windows 11).
    public static void DarkTitle(IntPtr h)
    {
        int on = 1, caption = Bg.B << 16 | Bg.G << 8 | Bg.R;
        try { DwmSetWindowAttribute(h, 20, ref on, 4); DwmSetWindowAttribute(h, 35, ref caption, 4); } catch { }
    }
}

class DarkMenuColors : ProfessionalColorTable
{
    public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
    public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
    public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
    public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
    public override Color MenuBorder { get { return Theme.GhostLine; } }
    public override Color MenuItemBorder { get { return Theme.Hover; } }
    public override Color MenuItemSelected { get { return Theme.Hover; } }
    public override Color SeparatorDark { get { return Theme.Border; } }
    public override Color SeparatorLight { get { return Theme.Card; } }
}

class MainForm : Form
{
    class Hit { public RectangleF R; public Action Click; public string Tip; public bool Slider; }
    enum Kind { Primary, Ghost, Icon, Danger }
    const int ThMin = 50, ThMax = 3000, ThStep = 50;

    Account[] acc = new Account[0];
    Account cur;
    string[] events = new string[0];
    bool autostart;

    // Rebuilt on every paint; mouse and keyboard use the last one.
    readonly List<Hit> hits = new List<Hit>();
    int hover = -1, pressed = -1, focus = -1, dragTh = -1;
    bool keyboard, dragging;
    float scale = 1, scroll;
    RectangleF clip = RectangleF.Empty, rowsBox, track;
    Graphics g;
    readonly ToolTip tip = new ToolTip();

    readonly Font r12 = Theme.Reg(12), r13 = Theme.Reg(13), r15 = Theme.Reg(15),
        s12 = Theme.Semi(12), s13 = Theme.Semi(13), s14 = Theme.Semi(14), s15 = Theme.Semi(15), s18 = Theme.Semi(18),
        s22 = Theme.Semi(22), s26 = Theme.Semi(26), s30 = Theme.Semi(30);

    public MainForm()
    {
        Text = "UniGate";
        Icon = Theme.AppIcon();
        BackColor = Theme.Bg;
        ForeColor = Theme.Text;
        DoubleBuffered = true;
        ResizeRedraw = true;
        StartPosition = FormStartPosition.CenterScreen;
        using (var gr = CreateGraphics()) scale = gr.DpiX / 96f;
        ClientSize = S(1000, 660);
        MinimumSize = SizeFromClientSize(S(920, 600));
        autostart = UniGate.AutoStart;
    }

    Size S(int w, int h) { return new Size((int)(w * scale), (int)(h * scale)); }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitle(Handle); }

    public void Fill(Account[] a, Account c, string[] ev) { acc = a; cur = c; events = ev; Invalidate(); }

    // ---------- painting ----------

    protected override void OnPaint(PaintEventArgs e)
    {
        g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        g.ScaleTransform(scale, scale);
        g.Clear(Theme.Bg);
        hits.Clear();
        float W = ClientSize.Width / scale, H = ClientSize.Height / scale;
        if (acc.Length == 0) PaintWelcome(W, H); else PaintMain(W, H);
        g = null;
    }

    void PaintMain(float W, float H)
    {
        const float P = 16, LW = 340, PoolH = 96, SetH = 168;
        float rw = W - LW - 3 * P, ch = H - 2 * P, half = (rw - P) / 2;
        var hero = new RectangleF(P, P, LW, ch - PoolH - P);
        PaintHero(hero);
        PaintPool(new RectangleF(P, hero.Bottom + P, LW, PoolH));
        var list = new RectangleF(2 * P + LW, P, rw, ch - SetH - P);
        PaintAccounts(list);
        PaintSettings(new RectangleF(list.X, list.Bottom + P, half, SetH));
        PaintLog(new RectangleF(list.X + half + P, list.Bottom + P, rw - half - P, SetH));
    }

    void PaintHero(RectangleF r)
    {
        Card(r);
        float x = r.X + 20, y = r.Y + 20, w = r.Width - 40;
        bool on = cur != null;

        string pill = on ? "Connected" : "Offline";
        var pr = new RectangleF(x, y, Wd(pill, s12) + 32, 26);
        Box(pr, 13, on ? Theme.AccentSoft : Theme.Chip);
        if (on) Dot(pr.X + 13, pr.Y + 13, 6, Theme.AccentSoft);
        Dot(pr.X + 13, pr.Y + 13, 4, on ? Theme.Accent : Theme.Grey);
        T(pill, s12, on ? Theme.Accent : Theme.ChipText, new RectangleF(pr.X + 23, pr.Y, pr.Width - 23, pr.Height), StringAlignment.Near, StringAlignment.Center);
        if (on) T("since " + UniGate.ConnectedAt.ToString("HH:mm"), r12, Theme.Muted, new RectangleF(x, y, w, 26), StringAlignment.Far, StringAlignment.Center);

        float by = r.Bottom - 20 - 44, top = y + 46, room = by - 16 - top;
        if (on)
        {
            const float Ring = 170, StatsH = 40;
            float y0 = top + Math.Max(0, (room - Ring - 24 - StatsH) / 2);
            var rr = new RectangleF(r.X + (r.Width - Ring) / 2 + 6, y0 + 6, Ring - 12, Ring - 12);
            double rem = cur.RemainingMB, quota = cur.QuotaMB;
            double pct = double.IsInfinity(rem) ? 1 : rem < 0 || quota <= 0 ? 0 : Math.Min(1, rem / quota);
            bool low = Low(cur);
            using (var pen = new Pen(Theme.Track, 12)) g.DrawEllipse(pen, rr);
            if (pct > 0.001)
                using (var pen = new Pen(low ? Theme.Amber : Theme.Accent, 12) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(pen, rr, -90, (float)(360 * pct));
            T(rem < 0 ? "\u2026" : UniGate.Fmt(rem), s26, Theme.Text, new RectangleF(rr.X, rr.Y + rr.Height / 2 - 30, rr.Width, 34), StringAlignment.Center, StringAlignment.Center);
            T(rem < 0 ? "reading quota" : "left of " + F(quota), r12, Theme.Muted, new RectangleF(rr.X, rr.Y + rr.Height / 2 + 6, rr.Width, 18), StringAlignment.Center, StringAlignment.Center);

            float sy = y0 + Ring + 24, cw = w / 3;
            string[] labels = { "Account", "Speed", "Auto-switch" };
            string[] values = { cur.User, cur.RateMBps > 0.05 ? cur.RateMBps.ToString("0.0") + " MB/s" : "idle", Eta(cur) };
            for (int i = 0; i < 3; i++)
            {
                var c = new RectangleF(x + i * cw + (i == 0 ? 0 : 12), sy, cw - 12, StatsH);
                if (i > 0) using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, x + i * cw, sy + 2, x + i * cw, sy + StatsH - 2);
                T(labels[i], r12, Theme.Muted, new RectangleF(c.X, c.Y, c.Width, 16));
                T(values[i], s15, Theme.Text, new RectangleF(c.X, c.Y + 18, c.Width, 22));
            }
        }
        else
        {
            float y0 = top + Math.Max(0, (room - 80) / 2);
            T("You are offline", s22, Theme.Text, new RectangleF(x, y0, w, 30));
            T("Smart connect logs in with the account that has the most quota left.", r13, Theme.Muted, new RectangleF(x, y0 + 38, w, 40), StringAlignment.Near, StringAlignment.Near, true);
        }

        Action smart = () => UniGate.Do(UniGate.SmartConnect);
        if (on)
        {
            Btn(new RectangleF(x, by, w - 142, 44), "Smart connect", "bolt", Kind.Primary, smart);
            Btn(new RectangleF(x + w - 132, by, 132, 44), "Disconnect", "power", Kind.Ghost, () => UniGate.Do(UniGate.Disconnect));
        }
        else Btn(new RectangleF(x, by, w, 44), "Smart connect", "bolt", Kind.Primary, smart);
    }

    void PaintPool(RectangleF r)
    {
        Card(r);
        float x = r.X + 20, w = r.Width - 40;
        double total = 0, quotas = 0;
        foreach (var a in acc) { if (a.RemainingMB > 0) total += a.RemainingMB; if (a.QuotaMB > 0 && !double.IsInfinity(a.QuotaMB)) quotas += a.QuotaMB; }
        T("Left this cycle, all accounts", r12, Theme.Muted, new RectangleF(x, r.Y + 16, w, 22), StringAlignment.Near, StringAlignment.Center);
        T(UniGate.Fmt(total), s18, Theme.Text, new RectangleF(x, r.Y + 14, w, 26), StringAlignment.Far, StringAlignment.Center);

        var bar = new RectangleF(x, r.Y + 48, w, 8);
        Box(bar, 4, Theme.Track);
        if (quotas > 0)
            using (var path = Theme.Round(bar, 4))
            {
                var st = g.Save();
                g.SetClip(path, CombineMode.Intersect);
                float bx = bar.X;
                foreach (var a in acc)
                {
                    if (a.RemainingMB <= 0 || double.IsInfinity(a.RemainingMB)) continue;
                    float sw = (float)(a.RemainingMB / quotas * w);
                    using (var b = new SolidBrush(a == cur ? Theme.Accent : Low(a) ? Theme.Amber : Theme.Grey)) g.FillRectangle(b, bx, bar.Y, sw, bar.Height);
                    bx += sw + 3;
                }
                g.Restore(st);
            }
        int ready = acc.Count(a => a != cur && Usable(a) && !Low(a));
        T(ready == 0 ? "No backup account ready" : ready + (ready == 1 ? " backup account ready" : " backup accounts ready"),
          r12, ready == 0 ? Theme.AmberText : Theme.Muted, new RectangleF(x, r.Y + 64, w, 18));
    }

    void PaintAccounts(RectangleF r)
    {
        Card(r);
        float hy = r.Y + 16;
        T("Accounts", s15, Theme.Text, new RectangleF(r.X + 20, hy, 100, 36), StringAlignment.Near, StringAlignment.Center);
        string n = acc.Length.ToString();
        var badge = new RectangleF(r.X + 20 + Wd("Accounts", s15) + 8, hy + 8, Wd(n, s12) + 14, 20);
        Box(badge, 6, Theme.Chip);
        T(n, s12, Theme.Muted, badge, StringAlignment.Center, StringAlignment.Center);
        float aw = Wd("Add account", r13) + 46;
        Btn(new RectangleF(r.Right - 16 - aw, hy, aw, 36), "Add account", "plus", Kind.Ghost, () => AddAccount(null));
        Btn(new RectangleF(r.Right - 16 - aw - 44, hy, 36, 36), null, "refresh", Kind.Icon, () => UniGate.Do(UniGate.RefreshAll), "Refresh quotas");

        const float RowH = 64, Gap = 8;
        rowsBox = new RectangleF(r.X + 16, hy + 48, r.Width - 32, r.Bottom - 16 - (hy + 48));
        float contentH = acc.Length * (RowH + Gap) - Gap;
        scroll = Math.Max(0, Math.Min(scroll, contentH - rowsBox.Height));
        var st = g.Save();
        g.SetClip(rowsBox);
        clip = rowsBox;
        for (int i = 0; i < acc.Length; i++)
        {
            var rr = new RectangleF(rowsBox.X, rowsBox.Y + i * (RowH + Gap) - scroll, rowsBox.Width, RowH);
            if (rr.Bottom > rowsBox.Y && rr.Y < rowsBox.Bottom) PaintRow(acc[i], rr);
        }
        clip = RectangleF.Empty;
        g.Restore(st);
        if (contentH > rowsBox.Height) // thin scroll indicator
        {
            float th = rowsBox.Height * rowsBox.Height / contentH, ty = rowsBox.Y + scroll / (contentH - rowsBox.Height) * (rowsBox.Height - th);
            Box(new RectangleF(r.Right - 7, ty, 3, th), 1.5f, Theme.GhostLine);
        }
    }

    void PaintRow(Account a, RectangleF r)
    {
        bool on = a == cur, low = Low(a), wrong = !on && a.Status.IndexOf("wrong password", StringComparison.OrdinalIgnoreCase) >= 0;
        Box(r, 12, on ? Theme.RowOn : Theme.Row);
        Outline(r, 12, on ? Color.FromArgb(100, Theme.Accent) : Theme.Border, 1);

        var av = new RectangleF(r.X + 14, r.Y + 14, 36, 36);
        Box(av, 10, on ? Theme.AccentSoft : Theme.Chip);
        T(a.User.Length > 2 ? a.User.Substring(a.User.Length - 2) : a.User, s12, on ? Theme.Accent : Theme.ChipText, av, StringAlignment.Center, StringAlignment.Center);

        float ax = r.Right - 12 - 110, x0 = r.X + 64, x1 = ax - 14;
        string chip; Color cb = Theme.Chip, cf = Theme.ChipText, bar = Theme.Grey;
        if (on) { chip = a.RateMBps > 0.05 ? "Active \u00B7 " + a.RateMBps.ToString("0.0") + " MB/s" : "Active"; cb = Theme.AccentSoft; cf = Theme.Accent; bar = low ? Theme.Amber : Theme.Accent; }
        else if (wrong) { chip = "Login failed"; cb = Theme.RedBg; cf = Theme.RedText; }
        else if (a.FailedUntil > DateTime.Now) { chip = "Skipped for now"; cb = Theme.AmberBg; cf = Theme.AmberText; }
        else if (a.Status.Contains("unreachable")) chip = "Unreachable";
        else if (a.RemainingMB < 0) chip = a.Status == "" ? "Checking\u2026" : "Error";
        else if (low) { chip = "Low"; cb = Theme.AmberBg; cf = Theme.AmberText; bar = Theme.Amber; }
        else chip = "Ready";

        float ly = r.Y + 12;
        float uw = Wd(a.User, s14);
        T(a.User, s14, Theme.Text, new RectangleF(x0, ly, uw + 2, 22), StringAlignment.Near, StringAlignment.Center);
        var cr = new RectangleF(x0 + uw + 10, ly + 2, Wd(chip, r12) + 16, 18);
        Box(cr, 9, cb);
        T(chip, r12, cf, cr, StringAlignment.Center, StringAlignment.Center);
        string of = " / " + F(a.QuotaMB);
        float ow = Wd(of, r13);
        T(of, r13, Theme.Muted, new RectangleF(x1 - ow, ly, ow + 1, 22), StringAlignment.Near, StringAlignment.Center);
        T(F(a.RemainingMB), s13, Theme.Text, new RectangleF(cr.Right + 8, ly, x1 - ow - cr.Right - 8, 22), StringAlignment.Far, StringAlignment.Center);
        if (a.Status != "" && !on) Reg(new RectangleF(x0, r.Y, x1 - x0, r.Height), null, a.Status);

        var tr = new RectangleF(x0, r.Y + 42, x1 - x0, 5);
        Box(tr, 2.5f, Theme.Track);
        double pct = double.IsInfinity(a.RemainingMB) ? 1 : a.RemainingMB < 0 || a.QuotaMB <= 0 ? 0 : Math.Min(1, a.RemainingMB / a.QuotaMB);
        if (pct > 0) Box(new RectangleF(tr.X, tr.Y, Math.Max(5, (float)(tr.Width * pct)), tr.Height), 2.5f, bar);

        if (on) return;
        var btn = new RectangleF(ax, r.Y + 15, 72, 34);
        var acct = a;
        if (wrong) Btn(btn, "Fix", null, Kind.Danger, () => AddAccount(acct.User), "Update the saved password");
        else Btn(btn, "Connect", null, Kind.Ghost, () => UniGate.Do(() => UniGate.Switch(acct, "manual")));
        Btn(new RectangleF(ax + 76, r.Y + 15, 34, 34), null, "trash", Kind.Icon, () => Remove(acct), "Remove account");
    }

    void PaintSettings(RectangleF r)
    {
        Card(r);
        float x = r.X + 18, w = r.Width - 36, y = r.Y + 16;
        int v = dragTh >= 0 ? dragTh : Math.Max(ThMin, Math.Min(ThMax, UniGate.Threshold));
        T("Auto-switch below", s14, Theme.Text, new RectangleF(x, y, w, 20), StringAlignment.Near, StringAlignment.Center);
        T(v + " MB", s14, Theme.Accent, new RectangleF(x, y, w, 20), StringAlignment.Far, StringAlignment.Center);

        track = new RectangleF(x + 9, y + 38, w - 18, 4);
        float kx = track.X + (v - ThMin) / (float)(ThMax - ThMin) * track.Width;
        int i = Reg(new RectangleF(x, y + 26, w, 28), null, null, true);
        Box(track, 2, Theme.Track);
        Box(new RectangleF(track.X, track.Y, kx - track.X, track.Height), 2, Theme.Accent);
        Dot(kx, track.Y + 2, i == hover || dragging ? 10 : 9, Theme.Text);
        if (keyboard && i == focus) using (var pen = new Pen(Theme.Accent, 2)) g.DrawEllipse(pen, kx - 13, track.Y + 2 - 13, 26, 26);

        T("Switches early enough to cover 45 s of download at the current speed.", r12, Theme.Muted, new RectangleF(x, y + 58, w, 34), StringAlignment.Near, StringAlignment.Near, true);

        float dy = r.Bottom - 52;
        using (var pen = new Pen(Theme.Border)) g.DrawLine(pen, x, dy, x + w, dy);
        T("Start with Windows", r13, Theme.Text, new RectangleF(x, dy, w - 56, 52), StringAlignment.Near, StringAlignment.Center);
        var sw = new RectangleF(x + w - 44, dy + 13, 44, 26);
        int si = Reg(sw, () => { autostart = !autostart; UniGate.AutoStart = autostart; Invalidate(); }, "Start UniGate when you sign in to Windows");
        Box(sw, 13, autostart ? Theme.Accent : (si == hover ? Theme.GhostLine : Hex2A));
        Dot(autostart ? sw.Right - 13 : sw.X + 13, sw.Y + 13, 10, Theme.Text);
        if (keyboard && si == focus) Outline(RectangleF.Inflate(sw, 3, 3), 16, Theme.Accent, 2);
    }
    static readonly Color Hex2A = Theme.Hex(0x2A3242);

    void PaintLog(RectangleF r)
    {
        Card(r);
        float x = r.X + 18, w = r.Width - 36, y = r.Y + 16;
        T("Activity", s14, Theme.Text, new RectangleF(x, y, w, 20), StringAlignment.Near, StringAlignment.Center);
        if (events.Length == 0) { T("Nothing yet", r13, Theme.Muted, new RectangleF(x, y + 32, w, 20)); return; }
        int max = (int)((r.Height - 52) / 24);
        for (int i = 0; i < events.Length && i < max; i++)
        {
            int t = events[i].IndexOf('\t');
            string time = events[i].Substring(0, t), text = events[i].Substring(t + 1);
            float ly = y + 32 + i * 24;
            Color dot = text.StartsWith("Connected") || text.StartsWith("Switched") ? Theme.Accent
                      : text.Contains("low") || text.Contains("No account") || text.Contains("failed") ? Theme.Amber : Theme.Grey;
            Dot(x + 3, ly + 10, 3, dot);
            T(time, r12, Theme.Muted, new RectangleF(x + 14, ly, 60, 20), StringAlignment.Near, StringAlignment.Center);
            T(text, r13, Theme.Text, new RectangleF(x + 72, ly, w - 72, 20), StringAlignment.Near, StringAlignment.Center);
            Reg(new RectangleF(x, ly, w, 20), null, text);
        }
    }

    void PaintWelcome(float W, float H)
    {
        float cw = Math.Min(820, W - 32), cx = (W - cw) / 2, colW = (cw - 24) / 3;
        float y = Math.Max(24, (H - 540) / 2);
        Theme.Glyph(g, "logo", new RectangleF((W - 64) / 2, y, 64, 64), Theme.Accent, 1.4f);
        T("Stay online when a quota runs out", s30, Theme.Text, new RectangleF(cx, y + 84, cw, 40), StringAlignment.Center, StringAlignment.Center);
        T("Add a few university accounts. UniGate logs in, keeps the session alive, and moves to the next account before the current one runs dry.",
          r15, Theme.Muted, new RectangleF((W - Math.Min(560, cw)) / 2, y + 134, Math.Min(560, cw), 48), StringAlignment.Center, StringAlignment.Near, true);
        string[,] steps = {
            { "Add your accounts", "Each login is checked with the gateway and stored encrypted on this PC." },
            { "Smart connect", "One click picks the account with the most quota left." },
            { "Switches on its own", "Near the limit it hops to the next account in about 0.1 s. Downloads keep going." } };
        float sy = y + 210;
        for (int i = 0; i < 3; i++)
        {
            var c = new RectangleF(cx + i * (colW + 12), sy, colW, 144);
            Card(c);
            var num = new RectangleF(c.X + 18, c.Y + 18, 28, 28);
            Box(num, 8, Theme.AccentSoft);
            T((i + 1).ToString(), s13, Theme.Accent, num, StringAlignment.Center, StringAlignment.Center);
            T(steps[i, 0], s14, Theme.Text, new RectangleF(c.X + 18, c.Y + 54, c.Width - 36, 20));
            T(steps[i, 1], r13, Theme.Muted, new RectangleF(c.X + 18, c.Y + 78, c.Width - 36, 60), StringAlignment.Near, StringAlignment.Near, true);
        }
        float bw = Wd("Add your first account", s14) + 64;
        Btn(new RectangleF((W - bw) / 2, sy + 180, bw, 48), "Add your first account", "plus", Kind.Primary, () => AddAccount(null));
        T("Lives in the tray. Close the window any time.", r12, Theme.Muted, new RectangleF(0, sy + 238, W, 18), StringAlignment.Center, StringAlignment.Center);
    }

    // ---------- drawing helpers ----------

    void Card(RectangleF r) { Box(r, 16, Theme.Card); Outline(r, 16, Theme.Border, 1); }
    void Box(RectangleF r, float rad, Color c) { using (var p = Theme.Round(r, rad)) using (var b = new SolidBrush(c)) g.FillPath(b, p); }
    void Outline(RectangleF r, float rad, Color c, float w)
    {
        using (var p = Theme.Round(new RectangleF(r.X + w / 2, r.Y + w / 2, r.Width - w, r.Height - w), rad)) using (var pen = new Pen(c, w)) g.DrawPath(pen, p);
    }
    void Dot(float cx, float cy, float rad, Color c) { using (var b = new SolidBrush(c)) g.FillEllipse(b, cx - rad, cy - rad, rad * 2, rad * 2); }

    static StringFormat Format(bool wrap, StringAlignment h, StringAlignment v)
    {
        var f = (StringFormat)StringFormat.GenericTypographic.Clone();
        f.FormatFlags |= StringFormatFlags.MeasureTrailingSpaces;
        if (!wrap) { f.FormatFlags |= StringFormatFlags.NoWrap; f.Trimming = StringTrimming.EllipsisCharacter; }
        else f.Trimming = StringTrimming.Word;
        f.Alignment = h; f.LineAlignment = v;
        return f;
    }
    void T(string s, Font f, Color c, RectangleF r, StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Near, bool wrap = false)
    {
        using (var sf = Format(wrap, h, v)) using (var b = new SolidBrush(c)) g.DrawString(s, f, b, r, sf);
    }
    float Wd(string s, Font f) { using (var sf = Format(false, StringAlignment.Near, StringAlignment.Near)) return g.MeasureString(s, f, PointF.Empty, sf).Width; }

    int Reg(RectangleF r, Action click, string tipText = null, bool slider = false)
    {
        if (!clip.IsEmpty) { r = RectangleF.Intersect(r, clip); if (r.IsEmpty) return -2; }
        hits.Add(new Hit { R = r, Click = click, Tip = tipText, Slider = slider });
        return hits.Count - 1;
    }

    void Btn(RectangleF r, string text, string glyph, Kind k, Action click, string tipText = null)
    {
        int i = Reg(r, click, tipText);
        bool hot = i >= 0 && i == hover;
        float rad = r.Height >= 40 ? 12 : 9;
        Color bg, fg, line = Color.Empty;
        switch (k)
        {
            case Kind.Primary: bg = hot ? Theme.AccentHot : Theme.Accent; fg = Theme.Ink; break;
            case Kind.Ghost: bg = hot ? Theme.Hover : Theme.Ghost; fg = Theme.Text; line = Theme.GhostLine; break;
            case Kind.Danger: bg = hot ? Theme.RedBg : Theme.Hex(0x1A1416); fg = Theme.RedText; line = Theme.Hex(0x3A2626); break;
            default: bg = hot ? Theme.Hover : Color.Transparent; fg = hot ? Theme.Text : Theme.Muted; break;
        }
        if (bg.A > 0) Box(r, rad, bg);
        if (!line.IsEmpty) Outline(r, rad, line, 1);
        var font = k == Kind.Primary ? s14 : r13;
        float gw = glyph == null ? 0 : 16, tw = text == null ? 0 : Wd(text, font), gap = glyph != null && text != null ? 8 : 0;
        float x = r.X + (r.Width - gw - gap - tw) / 2;
        if (glyph != null) Theme.Glyph(g, glyph, new RectangleF(x, r.Y + (r.Height - 16) / 2, 16, 16), fg, k == Kind.Primary ? 2.2f : 2f);
        if (text != null) T(text, font, fg, new RectangleF(x + gw + gap, r.Y, tw + 2, r.Height), StringAlignment.Near, StringAlignment.Center);
        if (keyboard && i >= 0 && i == focus) Outline(RectangleF.Inflate(r, 3, 3), rad + 3, Theme.Accent, 2);
    }

    // ---------- account helpers ----------

    static string F(double mb) { return mb < 0 ? "\u2014" : UniGate.Fmt(mb); }
    static bool Usable(Account a) { return a.RemainingMB >= 0 && a.FailedUntil < DateTime.Now; }
    static bool Low(Account a) { return a.RemainingMB >= 0 && !double.IsInfinity(a.RemainingMB) && a.RemainingMB <= UniGate.Threshold * 1.5; }
    static string Eta(Account a)
    {
        if (double.IsInfinity(a.RemainingMB)) return "never";
        if (a.RemainingMB < 0 || a.RateMBps <= 0.05) return "\u2014";
        double min = ((a.RemainingMB - UniGate.Threshold) / a.RateMBps - 45) / 60;
        if (min <= 0) return "now";
        return min >= 90 ? (min / 60).ToString("0.0") + " h" : "~" + Math.Round(min) + " min";
    }

    void Remove(Account a)
    {
        if (MessageBox.Show(this, "Remove " + a.User + " from UniGate? Its saved password is deleted.", "UniGate", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
        if (!UniGate.RemoveAccount(a)) MessageBox.Show(this, "Disconnect or switch away from this account first.", "UniGate");
    }

    void AddAccount(string user) { using (var f = new AddForm(user)) f.ShowDialog(this); }

    // ---------- input ----------

    PointF At(MouseEventArgs e) { return new PointF(e.X / scale, e.Y / scale); }
    int HitAt(PointF p) { for (int i = hits.Count - 1; i >= 0; i--) if (hits[i].R.Contains(p)) return i; return -1; }
    bool Active(int i) { return i >= 0 && i < hits.Count && (hits[i].Click != null || hits[i].Slider); }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = At(e);
        if (dragging) { Drag(p.X); return; }
        int h = HitAt(p);
        if (h == hover) return;
        hover = h;
        Cursor = Active(h) ? Cursors.Hand : Cursors.Default;
        tip.SetToolTip(this, h >= 0 && hits[h].Tip != null ? hits[h].Tip : "");
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button != MouseButtons.Left) return;
        keyboard = false;
        pressed = HitAt(At(e));
        if (pressed >= 0 && hits[pressed].Slider) { dragging = true; Drag(At(e).X); }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (dragging) { dragging = false; UniGate.Threshold = dragTh; dragTh = -1; Invalidate(); return; }
        int h = HitAt(At(e));
        if (h >= 0 && h == pressed && hits[h].Click != null) hits[h].Click();
        pressed = -1;
        Invalidate();
    }

    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); if (hover != -1) { hover = -1; Invalidate(); } }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        if (rowsBox.Contains(At(e))) { scroll -= e.Delta / 120f * 48; Invalidate(); }
    }

    void Drag(float x)
    {
        int v = ThMin + (int)Math.Round((x - track.X) / track.Width * (ThMax - ThMin) / ThStep) * ThStep;
        dragTh = Math.Max(ThMin, Math.Min(ThMax, v));
        Invalidate();
    }

    // Tab / Shift+Tab move between controls, Enter or Space activates, arrows move the slider, Esc hides to tray.
    protected override bool ProcessCmdKey(ref Message msg, Keys key)
    {
        if (key == Keys.Tab || key == (Keys.Tab | Keys.Shift))
        {
            int step = key == Keys.Tab ? 1 : -1;
            var act = Enumerable.Range(0, hits.Count).Where(Active).ToList();
            if (act.Count > 0)
            {
                int pos = act.IndexOf(focus);
                focus = act[pos < 0 ? (step > 0 ? 0 : act.Count - 1) : (pos + step + act.Count) % act.Count];
            }
            keyboard = true; Invalidate(); return true;
        }
        if ((key == Keys.Enter || key == Keys.Space) && Active(focus) && hits[focus].Click != null) { hits[focus].Click(); return true; }
        if ((key == Keys.Left || key == Keys.Right) && Active(focus) && hits[focus].Slider)
        {
            UniGate.Threshold = Math.Max(ThMin, Math.Min(ThMax, UniGate.Threshold + (key == Keys.Right ? ThStep : -ThStep)));
            Invalidate(); return true;
        }
        if (key == Keys.Escape) { Hide(); return true; }
        return base.ProcessCmdKey(ref msg, key);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!UniGate.Exiting && e.CloseReason == CloseReason.UserClosing) { e.Cancel = true; Hide(); }
        base.OnFormClosing(e);
    }
}

// Checks the login with the user portal (and reads the quota) before saving.
class AddForm : Form
{
    readonly TextBox user = new TextBox(), pass = new TextBox { UseSystemPasswordChar = true };
    readonly Label status = new Label { Left = 24, Top = 254, Width = 392, Height = 40 };
    readonly Button go = Flat("Check and save", true), cancel = Flat("Cancel", false);
    bool busy, verified, saveAnyway;

    public AddForm(string prefill)
    {
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        if (prefill == "") prefill = null;
        Text = prefill == null ? "Add account" : "Update account";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Card;
        ForeColor = Theme.Text;
        Font = Theme.Pt(10f, false);
        ClientSize = new Size(440, 400);

        Controls.Add(new Label { Text = Text, Left = 22, Top = 18, AutoSize = true, Font = Theme.Pt(15f, true) });
        Controls.Add(new Label { Text = "Your university Wi-Fi login. UniGate checks it with the gateway and reads the quota before saving.",
                                 Left = 24, Top = 54, Width = 392, Height = 40, ForeColor = Theme.Muted });
        Controls.Add(new Label { Text = "Username", Left = 24, Top = 104, AutoSize = true, Font = Theme.Pt(9.5f, true) });
        Field(user, 126);
        Controls.Add(new Label { Text = "Password", Left = 24, Top = 180, AutoSize = true, Font = Theme.Pt(9.5f, true) });
        var show = new Button { Text = "Show", Dock = DockStyle.Right, Width = 60, FlatStyle = FlatStyle.Flat, ForeColor = Theme.Muted, BackColor = Theme.Field, Cursor = Cursors.Hand, TabStop = false };
        show.FlatAppearance.BorderSize = 0;
        show.FlatAppearance.MouseOverBackColor = Theme.Hover;
        show.Click += (s, e) => { pass.UseSystemPasswordChar = !pass.UseSystemPasswordChar; show.Text = pass.UseSystemPasswordChar ? "Show" : "Hide"; };
        Field(pass, 202).Controls.Add(show);
        Controls.Add(status);
        Controls.Add(new Label { Text = "Encrypted with Windows DPAPI. Only your Windows user on this PC can read it.",
                                 Left = 24, Top = 298, Width = 392, Height = 36, ForeColor = Theme.Muted, Font = Theme.Pt(8.5f, false) });

        cancel.SetBounds(176, 340, 96, 40);
        cancel.DialogResult = DialogResult.Cancel;
        go.SetBounds(282, 340, 134, 40);
        go.Click += (s, e) => Go();
        Controls.Add(cancel);
        Controls.Add(go);
        AcceptButton = go;
        CancelButton = cancel;

        user.Text = prefill ?? "";
        user.TextChanged += (s, e) => Reset();
        pass.TextChanged += (s, e) => Reset();
        ActiveControl = prefill == null ? user : pass;
        ResumeLayout(false);
    }

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Theme.DarkTitle(Handle); }

    Panel Field(TextBox t, int top)
    {
        var p = new Panel { Left = 24, Top = top, Width = 392, Height = 40, BackColor = Theme.Field, Padding = new Padding(12, 11, 4, 0) };
        t.BorderStyle = BorderStyle.None;
        t.BackColor = Theme.Field;
        t.ForeColor = Theme.Text;
        t.Dock = DockStyle.Fill;
        p.Controls.Add(t);
        p.Paint += (s, e) => { using (var pen = new Pen(t.Focused ? Theme.Accent : Theme.GhostLine)) e.Graphics.DrawRectangle(pen, 0, 0, p.Width - 1, p.Height - 1); };
        t.Enter += (s, e) => p.Invalidate();
        t.Leave += (s, e) => p.Invalidate();
        Controls.Add(p);
        return p;
    }

    static Button Flat(string text, bool primary)
    {
        var b = new Button { Text = text, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand, Font = Theme.Pt(10f, true),
                             BackColor = primary ? Theme.Accent : Theme.Ghost, ForeColor = primary ? Theme.Ink : Theme.Text };
        b.FlatAppearance.BorderColor = primary ? Theme.Accent : Theme.GhostLine;
        b.FlatAppearance.MouseOverBackColor = primary ? Theme.AccentHot : Theme.Hover;
        return b;
    }

    void Say(string text, Color c) { status.Text = text; status.ForeColor = c; }

    void Reset()
    {
        if (busy) return;
        verified = saveAnyway = false;
        go.Text = "Check and save";
        Say("", Theme.Muted);
    }

    void Go()
    {
        if (busy) return;
        if (verified) { DialogResult = DialogResult.OK; return; }
        string u = user.Text.Trim(), p = pass.Text;
        if (u == "" || p == "") { Say("Enter both username and password.", Theme.RedText); return; }
        if (saveAnyway) { UniGate.AddAccount(u, p); DialogResult = DialogResult.OK; return; }
        busy = true;
        Say("Logging in to the user portal and reading quota\u2026", Theme.ChipText);
        UniGate.CheckAccount(u, p, (ok, info) =>
        {
            if (IsDisposed) return;
            busy = false;
            if (ok) { UniGate.AddAccount(u, p); verified = true; go.Text = "Done"; Say("\u2713  Login works \u00B7 " + info, Theme.Accent); }
            else if (info.IndexOf("wrong password", StringComparison.OrdinalIgnoreCase) >= 0) Say("Wrong username or password.", Theme.RedText);
            else { saveAnyway = true; go.Text = "Save anyway"; Say("Couldn't check it (" + info + "). Are you on the university Wi-Fi?", Theme.AmberText); }
        });
    }
}
