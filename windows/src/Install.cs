// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - install and uninstall without PowerShell.
// "Install HW Widget (Windows).cmd" compiles the widget straight into %LOCALAPPDATA%\HWWidget and runs it with
// --install: the exe self-tests, adds a shortcut to the user's Startup folder and starts. Nothing is copied,
// no registry Run value is written and nothing elevated runs unless --cpu-temp asks for the helper.
// C# 5 only: compiled by the in-box .NET Framework compiler (csc.exe v4.x).
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

namespace HwWidget
{
    internal sealed class InstallArgs
    {
        public bool CpuTemp, NoLaunch, KeepHelper;
        public string StartupDir;   // test seam: a scratch folder instead of the user's Startup folder

        public static InstallArgs Parse(string[] args, int from)
        {
            InstallArgs a = new InstallArgs();
            for (int i = from; i < args.Length; i++)
            {
                string s = args[i].ToLowerInvariant();
                if (s == "--cpu-temp") a.CpuTemp = true;
                else if (s == "--no-launch") a.NoLaunch = true;
                else if (s == "--keep-helper") a.KeepHelper = true;
                else if (s == "--startup" && i + 1 < args.Length) a.StartupDir = args[++i];
            }
            return a;
        }
    }

    internal static class AppInfo
    {
        public const string Version = "1.10.0";
        public const string HomeUrl = "https://github.com/Solarity-AI/system-stats-widget";
        // The maker, shown in the menu (never on the pill) and in the exe's Properties > Details.
        public const string Company = "Solarity AI LLC";
        public const string Copyright = "© 2026 Solarity AI LLC";
        public const string SiteUrl = "https://solarityai.com";
        public const string BrandLine = "by Solarity AI · solarityai.com";
    }

    // Finds "Uninstall HW Widget (Windows).cmd" for the menu's Uninstall item: in the folder the installer was run from
    // (it saves that folder in the settings folder), or 2 folders above a widget that runs from windows\bin.
    internal static class Uninstaller
    {
        public const string CmdName = "Uninstall HW Widget (Windows).cmd";
        public const string SourceFile = "install-source.txt";

        public static string Find() { return Find(Settings.Dir, Path.GetDirectoryName(SelfInstall.ExePath)); }

        // The folders are parameters so the self-test can use scratch ones.
        internal static string Find(string settingsDir, string exeDir)
        {
            try
            {
                string src = Path.Combine(settingsDir, SourceFile);
                if (File.Exists(src))
                {
                    string dir = File.ReadAllText(src).Trim();
                    if (dir.Length > 0 && File.Exists(Path.Combine(dir, CmdName))) return Path.Combine(dir, CmdName);
                }
                DirectoryInfo up = new DirectoryInfo(exeDir);
                if (up.Parent != null && up.Parent.Parent != null && File.Exists(Path.Combine(up.Parent.Parent.FullName, CmdName))) return Path.Combine(up.Parent.Parent.FullName, CmdName);
            }
            catch { }
            return null;
        }

        // cmd.exe /c start: the uninstaller gets its own window and outlives this widget, which it kills.
        internal static ProcessStartInfo StartInfo(string cmd)
        {
            ProcessStartInfo psi = new ProcessStartInfo("cmd.exe", "/c start \"\" \"" + cmd + "\"");
            psi.WorkingDirectory = Path.GetDirectoryName(cmd);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            return psi;
        }
    }

    internal static class Startup
    {
        public const string LinkName = "HW Widget.lnk";
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public static string LinkPath(string dir)
        {
            return Path.Combine(dir ?? Environment.GetFolderPath(Environment.SpecialFolder.Startup), LinkName);
        }

        public static bool Enabled { get { return File.Exists(LinkPath(null)) || RunValueExists(); } }

        // On: a Startup-folder shortcut to this exe. Both ways the old HKCU Run value (installs before v1.2) goes.
        public static bool Set(bool on, string dir)
        {
            bool ok = true;
            try
            {
                if (on) ShellLink.Create(LinkPath(dir), SelfInstall.ExePath, Path.GetDirectoryName(SelfInstall.ExePath));
                else if (File.Exists(LinkPath(dir))) File.Delete(LinkPath(dir));
            }
            catch { ok = false; }
            // Open the Run key for writing only when the old value is really there: an antivirus's behaviour monitor
            // counts every write-open of a Run key as a step towards "persistence", even one that changes nothing.
            if (dir == null && RunValueExists()) RemoveRunValue();
            return ok;
        }

        static bool RunValueExists()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) return k != null && k.GetValue("HWWidget") != null; }
            catch { return false; }
        }

        static void RemoveRunValue()
        {
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null) k.DeleteValue("HWWidget", false); }
            catch { }
        }
    }

    internal static class SelfInstall
    {
        // Exit codes, read by the .cmd scripts.
        public const int Ok = 0, SelfTestFailed = 3, StartupFailed = 4, HelperLeft = 5, HelperDeclined = 7, StartupAndHelperFailed = 8;

        // The gate passes only a report whose last line is "N passed, 0 failed".
        public static bool GatePasses(string lastLine)
        {
            return lastLine != null && Regex.IsMatch(lastLine, @"^\d+ passed, 0 failed$");
        }

        // The real file name: Application.ExecutablePath reads %41 in a folder name as "A".
        internal static string ExePath { get { return Process.GetCurrentProcess().MainModule.FileName; } }

        // Runs the self-test into the report and reads its last line; a self-test that throws fails the gate.
        internal static bool RunGate(Func<string, int> selfTest, string report)
        {
            try { File.Delete(report); } catch { }   // an old passing report must never pass a new build
            try { selfTest(report); }
            catch { return false; }
            string last = null;
            try { string[] lines = File.ReadAllLines(report); if (lines.Length > 0) last = lines[lines.Length - 1]; } catch { }
            return GatePasses(last);
        }

        public static int Install(InstallArgs a)
        {
            string exe = ExePath;
            string report = Path.Combine(Path.GetDirectoryName(exe), "selftest.txt");
            if (!RunGate(TestModes.SelfTest, report)) return SelfTestFailed;

            // The widget starts even when the shortcut fails: the installer then says it is running.
            bool linked = Startup.Set(true, a.StartupDir);
            if (TouchesTasks(a)) Watchdog.Register(exe);
            if (!a.NoLaunch) try { Process.Start(exe); } catch { }
            return Outcome(linked, a.CpuTemp, delegate { return HelperSetup.RunElevated("--install-helper"); });
        }

        // The helper is asked for even when the shortcut failed; both failing is its own code.
        internal static int Outcome(bool linked, bool cpuTemp, Func<bool> installHelper)
        {
            bool helperOk = !cpuTemp || installHelper();
            if (!linked && !helperOk) return StartupAndHelperFailed;
            if (!linked) return StartupFailed;
            if (!helperOk) return HelperDeclined;
            return Ok;
        }

        // The watchdog task is registered and deleted only for the real Startup folder: a test run with --startup
        // <scratch folder> never touches the computer's scheduled tasks.
        internal static bool TouchesTasks(InstallArgs a) { return a.StartupDir == null; }

        public static int Uninstall(InstallArgs a)
        {
            if (TouchesTasks(a)) Watchdog.Unregister();
            Startup.Set(false, a.StartupDir);
            if (a.KeepHelper) return Ok;
            if (HelperSetup.Installed) HelperSetup.RunElevated("--uninstall-helper");
            return HelperSetup.Installed ? HelperLeft : Ok;
        }
    }

    // Writes and reads .lnk files through the shell's own ShellLink object (no scripting host).
    internal static class ShellLink
    {
        [ComImport, Guid("00021401-0000-0000-C000-000000000046")] class CShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        public static void Create(string lnk, string target, string workDir)
        {
            IShellLinkW link = (IShellLinkW)new CShellLink();
            try
            {
                link.SetPath(target);
                link.SetWorkingDirectory(workDir);
                link.SetDescription("HW Widget: CPU, memory, disk and GPU on the taskbar");
                Directory.CreateDirectory(Path.GetDirectoryName(lnk));
                ((IPersistFile)link).Save(lnk, true);
            }
            finally { Marshal.ReleaseComObject(link); }
        }
    }
}
