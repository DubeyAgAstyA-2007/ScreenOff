// SudoVDA driver install and delete. Anything that changes Windows runs in a second, elevated copy of
// ScreenOff ("/driver ..."), which stages the files in an admin-only folder before using them.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Windows.Forms;
using Microsoft.Win32;

static class Driver
{
    public const string PinnedVersion = "1.10.9.289";
    // The drivers folder of this project on GitHub. shortcut: only reachable while the repository is public.
    public const string DownloadUrl = "https://raw.githubusercontent.com/DubeyAgAstyA-2007/ScreenOff/main/drivers/SudoVDA-1.10.9.289.zip";
    public const string PinnedSha256 = "270202934A4897AD499493ADD82FAA411C1CADD395857FDF7F68861B2C4B8A1A";
    static readonly string[] Files = { "SudoVDA.inf", "SudoVDA.dll", "sudovda.cat", "sudovda.cer", "nefconc.exe" };
    const string HardwareId = @"root\sudomaker\sudovda";
    const string DisplayClass = "4D36E968-E325-11CE-BFC1-08002BE10318";

    // ---------- what is installed (registry reads, no admin needed) ----------
    public static List<string> DeviceIds()
    {
        var found = new List<string>();
        using (var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\ROOT\DISPLAY"))
        {
            if (root == null) return found;
            foreach (var name in root.GetSubKeyNames())
                using (var k = root.OpenSubKey(name))
                {
                    var ids = k == null ? null : k.GetValue("HardwareID") as string[];
                    if (ids != null && Array.Exists(ids, i => string.Equals(i, HardwareId, StringComparison.OrdinalIgnoreCase)))
                        found.Add(@"ROOT\DISPLAY\" + name);
                }
        }
        return found;
    }

    // Version and oemNN.inf name of the installed driver; false when it isn't installed.
    public static bool Installed(out string version, out string inf)
    {
        version = inf = null;
        if (DeviceIds().Count == 0) return false;
        using (var root = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{" + DisplayClass + "}"))
        {
            if (root == null) return false;
            foreach (var name in root.GetSubKeyNames())
            {
                int n;
                if (!int.TryParse(name, out n)) continue; // "Properties" is admin-only
                using (var k = root.OpenSubKey(name))
                {
                    if (!string.Equals(k.GetValue("MatchingDeviceId") as string, HardwareId, StringComparison.OrdinalIgnoreCase)) continue;
                    version = k.GetValue("DriverVersion") as string;
                    inf = k.GetValue("InfPath") as string;
                    return true;
                }
            }
        }
        return false;
    }

    // ---------- getting the files ----------
    // Copies the driver files into dest. source: null = download the pinned zip; a .zip; or a SudoVDA.inf.
    public static void Stage(string source, string dest)
    {
        Directory.CreateDirectory(dest);
        if (source == null || source.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            byte[] zip;
            if (source == null)
            {
                ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2
                using (var web = new WebClient()) zip = web.DownloadData(DownloadUrl);
                CheckPinned(zip);
            }
            else zip = File.ReadAllBytes(source);

            // Only the expected file names are written, so a crafted zip can't place files elsewhere.
            using (var archive = new ZipArchive(new MemoryStream(zip)))
                foreach (var file in Files)
                {
                    ZipArchiveEntry entry = null;
                    foreach (var e in archive.Entries)
                        if (string.Equals(e.Name, file, StringComparison.OrdinalIgnoreCase)) entry = e;
                    if (entry == null) throw new IOException("The zip has no " + file);
                    using (var from = entry.Open())
                    using (var to = File.Create(Path.Combine(dest, file))) from.CopyTo(to);
                }
        }
        else
        {
            var folder = Path.GetDirectoryName(Path.GetFullPath(source));
            foreach (var file in Files)
            {
                var path = Path.Combine(folder, file);
                if (!File.Exists(path)) throw new IOException("The folder has no " + file);
                File.Copy(path, Path.Combine(dest, file), true);
            }
        }
    }

    public static void CheckPinned(byte[] data)
    {
        using (var sha = SHA256.Create())
            if (BitConverter.ToString(sha.ComputeHash(data)).Replace("-", "") != PinnedSha256)
                throw new IOException("The downloaded file doesn't match the known-good driver, so it was not installed.");
    }

    // Who signed a driver the user picked (shown before it is trusted).
    public static X509Certificate2 Certificate(string source)
    {
        var temp = Path.Combine(Path.GetTempPath(), "ScreenOff-check-" + Guid.NewGuid().ToString("N"));
        try
        {
            Stage(source, temp);
            return new X509Certificate2(File.ReadAllBytes(Path.Combine(temp, "sudovda.cer")));
        }
        finally { try { Directory.Delete(temp, true); } catch { } }
    }

    // ---------- elevated side ----------
    // args: /driver install|reset [source thumbprint]  |  /driver delete
    public const int DownloadFailed = 2; // exit code: Reset asks for a file instead

    public static void RunElevated(string[] args)
    {
        try
        {
            bool reboot;
            string done;
            bool reset = args.Length > 1 && args[1] == "reset";
            if (args.Length > 1 && args[1] == "delete") { reboot = Delete(); done = "Virtual display driver uninstalled."; }
            else { reboot = Install(args.Length > 2 ? args[2] : null, args.Length > 3 ? args[3] : null, reset); done = reset ? "Virtual display driver reset." : "Virtual display driver installed."; }
            MessageBox.Show(done + (reboot ? " Restart your PC to finish." : ""), "ScreenOff", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            var text = ex.Message;
            if (ex is WebException && args.Length > 1 && args[1] == "reset") { Environment.ExitCode = DownloadFailed; return; } // nothing removed yet; the window offers Browse
            if (ex is WebException) text = "Couldn't download the virtual display driver (" + text + ").\n\nCheck your internet connection, or use Browse to install a driver file you already have.";
            MessageBox.Show(text, "ScreenOff", MessageBoxButtons.OK, MessageBoxIcon.Error);
            Environment.ExitCode = 1;
        }
    }

    // reset: remove the current driver after the fresh copy is staged and checked, so a failed download removes nothing.
    static bool Install(string source, string thumbprint, bool reset = false)
    {
        // Windows\Temp + a new folder created while elevated: normal programs can't swap the files.
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Temp\ScreenOff-" + Guid.NewGuid().ToString("N"));
        try
        {
            Stage(source, dir);
            var cer = Path.Combine(dir, "sudovda.cer");
            if (thumbprint != null && new X509Certificate2(File.ReadAllBytes(cer)).Thumbprint != thumbprint)
                throw new IOException("The certificate changed after you confirmed it. Nothing was installed.");
            bool reboot = reset && Delete();

            Check("certutil.exe", "-addstore -f root \"" + cer + "\"", dir);
            Check("certutil.exe", "-addstore -f TrustedPublisher \"" + cer + "\"", dir);
            var nefcon = Path.Combine(dir, "nefconc.exe");
            var device = " --hardware-id " + HardwareId + " --class-guid \"" + DisplayClass + "\"";
            Run(nefcon, "--remove-device-node" + device, dir); // fails when nothing is installed yet: fine
            Check(nefcon, "--create-device-node --class-name Display" + device, dir);
            return Check(nefcon, "--install-driver --inf-path \"" + Path.Combine(dir, "SudoVDA.inf") + "\"", dir) == 3010 || reboot;
        }
        finally { try { Directory.Delete(dir, true); } catch { } }
    }

    static bool Delete()
    {
        string version, inf;
        Installed(out version, out inf);
        var system = Environment.SystemDirectory;
        bool reboot = false;
        foreach (var id in DeviceIds()) reboot |= Check("pnputil.exe", "/remove-device \"" + id + "\"", system) == 3010;
        // Only a third-party package (oemNN.inf) is ever deleted.
        if (inf != null && inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase))
            reboot |= Check("pnputil.exe", "/delete-driver " + inf + " /uninstall /force", system) == 3010;
        Run("certutil.exe", "-delstore Root sudovda@su.mk", system); // stop trusting the driver's certificate
        Run("certutil.exe", "-delstore TrustedPublisher sudovda@su.mk", system);
        return reboot;
    }

    static int Check(string exe, string arguments, string dir)
    {
        int code = Run(exe, arguments, dir);
        if (code != 0 && code != 3010)
            throw new IOException("Driver setup didn't finish. Restart your PC, then open ScreenOff > Settings and click Reset.\n\nDetails for support: " + Path.GetFileName(exe) + " code " + code);
        return code;
    }

    static int Run(string exe, string arguments, string dir)
    {
        if (!Path.IsPathRooted(exe)) exe = Path.Combine(Environment.SystemDirectory, exe);
        using (var p = Process.Start(new ProcessStartInfo(exe, arguments)
            { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir }))
        {
            p.WaitForExit();
            return p.ExitCode;
        }
    }
}
