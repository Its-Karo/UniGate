using System.Net;
using System.Runtime.InteropServices;
using UniGate.Core;
using UniGate.Network;
using UniGate.SystemIntegration;
using UniGate.UI;

namespace UniGate;

internal static class Program
{
    private const string AppMutexName = "UniGate_single_instance";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length > 0 && args[0] == "--selftest")
        {
            return RunSelfTest();
        }

        using var mutex = new Mutex(true, AppMutexName, out bool isFirstInstance);
        if (!isFirstInstance)
        {
            return 0;
        }

        ApplicationConfiguration.Initialize();

        var uiContext = new WindowsFormsSynchronizationContext();
        SynchronizationContext.SetSynchronizationContext(uiContext);

        var engine = new UniGateEngine(uiContext);
        MainForm? form = null;

        void ShowMainForm()
        {
            if (form == null || form.IsDisposed)
            {
                form = new MainForm(engine);
            }
            form.Show();
            form.WindowState = FormWindowState.Normal;
            form.Activate();
            form.RefreshFromEngine();
        }

        void ShowAbout()
        {
            ShowMainForm();
            form?.OpenAbout();
        }

        void ExitApp()
        {
            engine.Stop();
            Application.Exit();
        }

        using var trayManager = new TrayManager(engine, ShowMainForm, ShowAbout, ExitApp);

        var existingAccounts = engine.GetAccountsSnapshot();
        if (existingAccounts.Length == 0)
        {
            ShowMainForm();
        }
        else
        {
            engine.Run("Finding account…", engine.SmartConnect);
        }

        Application.Run();
        return 0;
    }

    public static int RunSelfTest()
    {
        const string sampleRow =
            "<label id='Language.CycleDownloadedData'></label>&nbsp; </td>" +
            " <td class=\"tabletext\" width=\"15%\"> 9000&nbsp;<label id='Language.MB'></label> </td>" +
            " <td class=\"tabletext\" width=\"15%\"> 5722.15&nbsp;<label id='Language.MB'></label> </td>" +
            " <td class=\"tabletext\" width=\"15%\"> 5.86&nbsp;<label id='Language.MB'></label> </td>" +
            " <td class=\"tabletext\" width=\"15%\"> 5728.01&nbsp;<label id='Language.MB'></label> </td>" +
            " <td class=\"tabletext\" width=\"15%\"> 3271.99&nbsp;<label id='Language.MB'></label> </td> </tr>";

        bool ok = QuotaParser.ParseQuota(sampleRow, out double q, out double r) && Math.Abs(q - 9000) < 0.001 && Math.Abs(r - 3271.99) < 0.001;
        ok &= QuotaParser.ParseQuota(sampleRow.Replace("3271.99&nbsp;<label id='Language.MB'>", "1.5&nbsp;<label id='Language.GB'>"), out q, out r) && Math.Abs(r - 1536) < 0.001;
        ok &= !QuotaParser.ParseQuota("<html>login</html>", out _, out _);
        ok &= double.IsPositiveInfinity(QuotaParser.ParseSize(" <label id='Language.NAWithDot'></label> "));

        string loginXml = "<status><![CDATA[LIVE]]></status>";
        ok &= QuotaParser.ExtractXmlTag(loginXml, "status") == "LIVE";

        string ackXml = "<ack>ack</ack>";
        ok &= QuotaParser.ExtractXmlTag(ackXml, "ack") == "ack";

        return ok ? 0 : 1;
    }
}
