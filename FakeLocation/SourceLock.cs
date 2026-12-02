using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;
using Microsoft.Win32;

namespace FakeLocation;

/// <summary>
/// Makes Windows always fall back to the Default (fake) location, whatever the network:
/// turns off the Windows Location Provider (Wi-Fi / cell-tower / IP positioning) through its
/// group policy and disables GNSS/GPS sensor devices (e.g. the GPS in a SIM/LTE modem).
/// Needs admin; everything is undone by <see cref="Disable"/>.
/// </summary>
public static class SourceLock
{
    const string PolicyKey = @"SOFTWARE\Policies\Microsoft\Windows\LocationAndSensors";
    const string PolicyValue = "DisableWindowsLocationProvider";

    const string HostsPath = @"C:\Windows\System32\drivers\etc\hosts";
    const string HostsMarker = "# FakeLocation";
    // Microsoft's Wi-Fi / cell positioning servers used by the Windows location service.
    const string HostsLines =
        "'0.0.0.0 inference.location.live.net # FakeLocation'," +
        "'0.0.0.0 location-inference-westus.cloudapp.net # FakeLocation'," +
        "'0.0.0.0 gpsonextra.net # FakeLocation'";

    static string StateFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FakeLocation", "disabled-sensors.txt");

    public static bool IsOn
    {
        get
        {
            using var k = Registry.LocalMachine.OpenSubKey(PolicyKey);
            if (k?.GetValue(PolicyValue) is not int v || v != 1) return false;
            // v1.2.1+: the lock also blocks the Wi-Fi positioning server; older locks count as off so a re-tick upgrades them.
            try { return File.ReadAllText(HostsPath).Contains("inference.location.live.net " + HostsMarker); }
            catch { return true; }
        }
    }

    public static bool IsAdmin => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>Runs "FakeLocation lock on|off" elevated (UAC prompt). Returns false if the user said no.</summary>
    public static bool RunElevated(bool on)
    {
        try
        {
            using var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, on ? "lock on" : "lock off")
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            })!;
            p.WaitForExit();
            if (p.ExitCode != 0) throw new InvalidOperationException("قفل منابع لوکیشن انجام نشد (کد " + p.ExitCode + ").");
            return true;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return false; } // UAC cancelled
    }

    public static string Enable()
    {
        using (var k = Registry.LocalMachine.CreateSubKey(PolicyKey))
            k.SetValue(PolicyValue, 1, RegistryValueKind.DWord);

        // GNSS/GPS sensors (built-in or inside a SIM modem). Remember them so "off" re-enables exactly these.
        var ids = PowerShell(
            "Get-PnpDevice -PresentOnly -ErrorAction SilentlyContinue | " +
            "Where-Object { $_.Status -eq 'OK' -and ($_.Class -eq 'Sensor' -or $_.Class -eq 'Location') -and " +
            "$_.FriendlyName -match 'GNSS|GPS|Location|Geoloc|Positioning' } | " +
            "ForEach-Object { Disable-PnpDevice -InstanceId $_.InstanceId -Confirm:$false -ErrorAction SilentlyContinue; $_.InstanceId }")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (ids.Length > 0)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(StateFile)!);
            var all = (File.Exists(StateFile) ? File.ReadAllLines(StateFile) : []).Concat(ids).Distinct();
            File.WriteAllLines(StateFile, all);
        }
        // Newer Windows 11 builds still resolve Wi-Fi access points through the location service even with
        // the provider policy set. Cut that path too: no internet for lfsvc, no Microsoft positioning
        // server, and no cached Wi-Fi tiles, so Windows has nothing better than the Default location.
        PowerShell(EnableScript);
        RestartService();
        return $"locked (sensors disabled: {ids.Length})";
    }

    static readonly string EnableScript =
        "Stop-Service lfsvc -Force -ErrorAction SilentlyContinue;" +
        "if (-not (Get-NetFirewallRule -Name 'FakeLocation-lfsvc' -ErrorAction SilentlyContinue)) {" +
        " New-NetFirewallRule -Name 'FakeLocation-lfsvc' -DisplayName 'FakeLocation: block Windows location service (Wi-Fi positioning)'" +
        " -Direction Outbound -Service lfsvc -Action Block -Profile Any | Out-Null };" +
        $"$h='{HostsPath}'; $t=Get-Content $h -Raw; if ($t -notmatch '{HostsMarker}') {{" +
        $" Add-Content $h -Value (\"`r`n\" + (({HostsLines}) -join \"`r`n\")) }};" +
        "foreach ($d in @(\"$env:ProgramData\\Microsoft\\Windows\\LfSvc\", \"$env:windir\\System32\\config\\systemprofile\\AppData\\Local\\Microsoft\\Windows\\LfSvc\"," +
        " \"$env:windir\\ServiceProfiles\\LocalService\\AppData\\Local\\Microsoft\\Windows\\LfSvc\")) {" +
        " Get-ChildItem $d -Recurse -Directory -Filter '*Cache*' -ErrorAction SilentlyContinue | Remove-Item -Recurse -Force -ErrorAction SilentlyContinue };" +
        "ipconfig /flushdns | Out-Null";

    static readonly string DisableScript =
        "Remove-NetFirewallRule -Name 'FakeLocation-lfsvc' -ErrorAction SilentlyContinue;" +
        $"$h='{HostsPath}'; $l=[IO.File]::ReadAllLines($h) | Where-Object {{ $_ -notmatch '{HostsMarker}' }}; [IO.File]::WriteAllLines($h, [string[]]$l);" +
        "ipconfig /flushdns | Out-Null";

    public static string Disable()
    {
        using (var k = Registry.LocalMachine.OpenSubKey(PolicyKey, writable: true))
            k?.DeleteValue(PolicyValue, false);

        int n = 0;
        if (File.Exists(StateFile))
        {
            foreach (var id in File.ReadAllLines(StateFile).Where(l => l.Trim().Length > 0))
            {
                PowerShell($"Enable-PnpDevice -InstanceId '{id.Replace("'", "''")}' -Confirm:$false -ErrorAction SilentlyContinue");
                n++;
            }
            File.Delete(StateFile);
        }
        PowerShell(DisableScript);
        RestartService();
        return $"unlocked (sensors re-enabled: {n})";
    }

    // The location service reads the policy at start: restart it so the change applies now.
    static void RestartService() =>
        PowerShell("Restart-Service lfsvc -Force -ErrorAction SilentlyContinue");

    /// <summary>For tests: the scripts Enable/Disable run, without running them.</summary>
    internal static string[] DebugScripts() => [EnableScript, DisableScript];

    static string PowerShell(string script)
    {
        var psi = new ProcessStartInfo("powershell.exe")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        };
        foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command", script })
            psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        var output = p.StandardOutput.ReadToEnd();
        p.WaitForExit();
        return output;
    }
}
