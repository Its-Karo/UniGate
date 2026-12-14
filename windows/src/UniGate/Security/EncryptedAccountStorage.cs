using System.Security.Cryptography;
using System.Text;
using UniGate.Core;

namespace UniGate.Security;

public class EncryptedAccountStorage
{
    private readonly string _dir;
    private readonly string _accountsFile;
    private readonly string _legacyFile;

    public EncryptedAccountStorage(string? customDir = null)
    {
        _dir = customDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "UniGate");
        _accountsFile = Path.Combine(_dir, "accounts.bin");
        _legacyFile = Path.Combine(_dir, "account.bin");
    }

    public (List<Account> accounts, int thresholdMB) Load()
    {
        var accounts = new List<Account>();
        int thresholdMB = 300;

        try
        {
            string plain;
            if (File.Exists(_accountsFile))
            {
                plain = DecryptFile(_accountsFile);
            }
            else if (File.Exists(_legacyFile))
            {
                plain = "threshold=300\n" + DecryptFile(_legacyFile).Replace("\n", "\t");
            }
            else
            {
                return (accounts, thresholdMB);
            }

            foreach (var rawLine in plain.Split('\n'))
            {
                string line = rawLine.TrimEnd('\r');
                if (string.IsNullOrEmpty(line)) continue;

                if (line.StartsWith("threshold=", StringComparison.OrdinalIgnoreCase))
                {
                    if (int.TryParse(line[10..], out int val) && val >= 50)
                    {
                        thresholdMB = val;
                    }
                    continue;
                }

                int tabIdx = line.IndexOf('\t');
                if (tabIdx > 0)
                {
                    string user = line[..tabIdx].Trim();
                    string pass = line[(tabIdx + 1)..];
                    if (!string.IsNullOrEmpty(user))
                    {
                        accounts.Add(new Account { User = user, Pass = pass });
                    }
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to load accounts: {ex.Message}");
        }

        return (accounts, thresholdMB);
    }

    public void Save(IEnumerable<Account> accounts, int thresholdMB)
    {
        try
        {
            var sb = new StringBuilder($"threshold={thresholdMB}");
            foreach (var a in accounts)
            {
                if (!string.IsNullOrEmpty(a.User))
                {
                    sb.Append('\n').Append(a.User).Append('\t').Append(a.Pass);
                }
            }

            Directory.CreateDirectory(_dir);
            byte[] plainBytes = Encoding.UTF8.GetBytes(sb.ToString());
            byte[] cipherBytes = ProtectedData.Protect(plainBytes, null, DataProtectionScope.CurrentUser);
            File.WriteAllBytes(_accountsFile + ".tmp", cipherBytes);
            File.Move(_accountsFile + ".tmp", _accountsFile, true);
        }
        catch (Exception ex)
        {
            throw new IOException("Unable to save accounts", ex);
        }
    }

    private static string DecryptFile(string filePath)
    {
        byte[] cipherBytes = File.ReadAllBytes(filePath);
        byte[] plainBytes = ProtectedData.Unprotect(cipherBytes, null, DataProtectionScope.CurrentUser);
        return Encoding.UTF8.GetString(plainBytes);
    }
}
