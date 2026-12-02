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

    static string StateFile => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "FakeLocation", "disabled-sensors.txt");

    public static bool IsOn
    {
        get
        {
            using var k = Registry.LocalMachine.OpenSubKey(PolicyKey);
            return k?.GetValue(PolicyValue) is int v && v == 1;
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
        RestartService();
        return $"locked (sensors disabled: {ids.Length})";
    }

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
        RestartService();
        return $"unlocked (sensors re-enabled: {n})";
    }

    // The location service reads the policy at start: restart it so the change applies now.
    static void RestartService() =>
        PowerShell("Restart-Service lfsvc -Force -ErrorAction SilentlyContinue");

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
