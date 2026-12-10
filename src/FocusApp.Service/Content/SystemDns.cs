using System.Net.NetworkInformation;
using System.Text.Json;
using FocusApp.Core.Config;

namespace FocusApp.Service.Content;

internal sealed class SystemDns : IDisposable
{
    private const string RuleKey = @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\DnsPolicyConfig\{F0C05E00-6B3D-4B7E-9A15-2D8F0C6B4E71}";
    private bool _applied;

    public bool Apply()
    {
        try
        {
            if (!File.Exists(FocusPaths.DnsBackupFile))
            {
                SaveBackup();
            }

            var nrpt = WriteNrpt();
            var adapters = PointAdapters();
            if (!nrpt && adapters == 0)
            {
                ServiceLog.Write("Focus could not take over DNS. Browsing was left open.");
                RollBack();
                return false;
            }

            _applied = true;
            NetworkChange.NetworkAddressChanged += OnNetwork;
            Run("ipconfig.exe", "/flushdns");
            ServiceLog.Write("Website lookups now go through Focus.");
            return true;
        }
        catch (Exception ex)
        {
            ServiceLog.Write("DNS setup failed: " + ex.Message);
            RollBack();
            return false;
        }
    }

    private void RollBack()
    {
        _applied = true;
        Restore();
    }

    public void Reapply()
    {
        if (!_applied)
        {
            return;
        }

        var missing = !NrptPointsAtLoopback();
        WriteNrpt();
        PointAdapters();
        if (missing)
        {
            Run("ipconfig.exe", "/flushdns");
            ServiceLog.Write("DNS settings were changed and have been put back.");
        }
    }

    private static bool NrptPointsAtLoopback()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(RuleKey, writable: false);
            return key?.GetValue("GenericDNSServers") is string servers
                && servers.Contains("127.0.0.1", StringComparison.Ordinal);
        }
        catch
        {
            return false;
        }
    }

    public void Restore()
    {
        if (!_applied)
        {
            return;
        }

        _applied = false;
        try
        {
            NetworkChange.NetworkAddressChanged -= OnNetwork;
        }
        catch
        {
            // The callback may already have been removed.
        }

        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                @"SYSTEM\CurrentControlSet\Services\Dnscache\Parameters\DnsPolicyConfig",
                writable: true);
            key?.DeleteSubKey("{F0C05E00-6B3D-4B7E-9A15-2D8F0C6B4E71}", throwOnMissingSubKey: false);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Could not remove the DNS rule: " + ex.Message);
        }

        RestoreAdapters();
        Run("ipconfig.exe", "/flushdns");
        ServiceLog.Write("System DNS was restored.");
    }

    public void Dispose() => Restore();

    private void OnNetwork(object? sender, EventArgs e)
    {
        if (!_applied)
        {
            return;
        }

        try
        {
            WriteNrpt();
            PointAdapters();
        }
        catch (Exception ex)
        {
            ServiceLog.Write("DNS could not be re-applied after a network change: " + ex.Message);
        }
    }

    private static bool WriteNrpt()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.LocalMachine.CreateSubKey(RuleKey, writable: true);
            if (key is null)
            {
                return false;
            }

            key.SetValue("ConfigOptions", 8, Microsoft.Win32.RegistryValueKind.DWord);
            key.SetValue("Name", ".", Microsoft.Win32.RegistryValueKind.String);
            key.SetValue("GenericDNSServers", "127.0.0.1", Microsoft.Win32.RegistryValueKind.String);
            key.SetValue("Version", 2, Microsoft.Win32.RegistryValueKind.DWord);
            key.SetValue("Comment", "Focus", Microsoft.Win32.RegistryValueKind.String);
            return true;
        }
        catch (Exception ex)
        {
            ServiceLog.Write("The DNS policy rule could not be written: " + ex.Message);
            return false;
        }
    }

    private static int PointAdapters()
    {
        var changed = 0;
        foreach (var adapter in UpAdapters())
        {
            if (Run("netsh.exe", "interface ipv4 set dnsservers name=\"" + adapter + "\" static 127.0.0.1 primary validate=no") == 0)
            {
                changed++;
            }

            Run("netsh.exe", "interface ipv6 set dnsservers name=\"" + adapter + "\" static ::1 primary validate=no");
        }

        return changed;
    }

    private static void SaveBackup()
    {
        var rows = new List<AdapterBackup>();
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (!IsUseful(nic))
            {
                continue;
            }

            var addresses = nic.GetIPProperties().DnsAddresses
                .Select(address => address.ToString())
                .Where(address => address is not "127.0.0.1" and not "::1")
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            rows.Add(new AdapterBackup
            {
                Name = nic.Name,
                V4 = addresses.Where(address => address.Contains('.')).ToList(),
                V6 = addresses.Where(address => address.Contains(':')).ToList(),
                Dhcp4 = LooksLikeDhcp(nic.Name),
            });
        }

        Directory.CreateDirectory(FocusPaths.ServiceDataDirectory);
        File.WriteAllText(FocusPaths.DnsBackupFile, JsonSerializer.Serialize(rows));
    }

    private static void RestoreAdapters()
    {
        if (!File.Exists(FocusPaths.DnsBackupFile))
        {
            return;
        }

        try
        {
            var rows = JsonSerializer.Deserialize<List<AdapterBackup>>(File.ReadAllText(FocusPaths.DnsBackupFile)) ?? [];
            foreach (var row in rows)
            {
                if (string.IsNullOrWhiteSpace(row.Name))
                {
                    continue;
                }

                var name = row.Name.Replace("\"", "", StringComparison.Ordinal);
                if (row.Dhcp4 || row.V4.Count == 0)
                {
                    Run("netsh.exe", "interface ipv4 set dnsservers name=\"" + name + "\" source=dhcp");
                }
                else
                {
                    Run("netsh.exe", "interface ipv4 set dnsservers name=\"" + name + "\" static " + row.V4[0] + " primary validate=no");
                    for (var i = 1; i < row.V4.Count; i++)
                    {
                        Run("netsh.exe", "interface ipv4 add dnsservers name=\"" + name + "\" " + row.V4[i] + " index=" + (i + 1) + " validate=no");
                    }
                }

                if (row.V6.Count == 0)
                {
                    Run("netsh.exe", "interface ipv6 set dnsservers name=\"" + name + "\" source=dhcp");
                }
                else
                {
                    Run("netsh.exe", "interface ipv6 set dnsservers name=\"" + name + "\" static " + row.V6[0] + " primary validate=no");
                }
            }

            File.Delete(FocusPaths.DnsBackupFile);
        }
        catch (Exception ex)
        {
            ServiceLog.Write("Saved DNS settings could not be restored: " + ex.Message);
        }
    }

    private static bool LooksLikeDhcp(string name)
    {
        try
        {
            var output = Capture("netsh.exe", "interface ipv4 show dnsservers name=\"" + name.Replace("\"", "", StringComparison.Ordinal) + "\"");
            return output.Contains("DHCP", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return true;
        }
    }

    private static IEnumerable<string> UpAdapters()
    {
        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (IsUseful(nic))
            {
                yield return nic.Name.Replace("\"", "", StringComparison.Ordinal);
            }
        }
    }

    private static bool IsUseful(NetworkInterface nic) =>
        nic.OperationalStatus == OperationalStatus.Up
        && nic.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel
        && !string.IsNullOrWhiteSpace(nic.Name);

    private static int Run(string file, string arguments)
    {
        try
        {
            using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, arguments)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            if (process is null)
            {
                return 1;
            }

            process.WaitForExit(15000);
            return process.ExitCode;
        }
        catch
        {
            return 1;
        }
    }

    private static string Capture(string file, string arguments)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(file, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        });
        if (process is null)
        {
            return "";
        }

        var text = process.StandardOutput.ReadToEnd();
        process.WaitForExit(8000);
        return text;
    }

    private sealed class AdapterBackup
    {
        public string Name { get; set; } = "";

        public bool Dhcp4 { get; set; } = true;

        public List<string> V4 { get; set; } = [];

        public List<string> V6 { get; set; } = [];
    }
}
