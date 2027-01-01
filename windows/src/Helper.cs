// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - opt-in CPU temperature helper.
// Some laptops (for example Intel Lunar Lake) expose no CPU temperature to normal users: the only ACPI zone is a
// placeholder and the real sensors (Intel Dynamic Tuning / ESIF in root\wmi) are admin-only. Windows can lose the
// class of those sensors at a restart while the driver still gives the data, so the helper also reads the driver's
// data block by its id, without the class. After 1 UAC prompt
// this installs a tiny copy of the widget as a SYSTEM scheduled task that reads those sensors and writes the value
// to an admin-only folder that the widget reads without admin rights.
// Safety: the elevated binary lives in %ProgramFiles% (admin-only), never in a user-writable folder, and it only
// reads WMI and writes 1 small file in %ProgramData%\HWWidget, whose ACL lets users read but not write.
// C# 5 only: compiled by the in-box .NET Framework compiler (csc.exe v4.x).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace HwWidget
{
    // ------------------------------------------------------------------ pure parts (unit-tested)
    public static class EsifPicker
    {
        // ESIF reports deg C on current drivers; older ones use Kelvin or tenths of Kelvin.
        public static double ToCelsius(double raw)
        {
            if (double.IsNaN(raw) || raw <= 0) return double.NaN;
            double c = raw > 1000 ? raw / 10.0 - 273.15 : raw > 200 ? raw - 273.15 : raw;
            return c >= 10 && c <= 115 ? Math.Round(c, 1) : double.NaN;
        }

        // The hottest live participant is the processor die on every DTT platform we know (TCPU/IA/GT/SoC sit on it).
        public static double Pick(IEnumerable<double> rawTemps)
        {
            double best = double.NaN;
            foreach (double raw in rawTemps)
            {
                double c = ToCelsius(raw);
                if (Math.Abs(c - 27.85) < 0.06) continue;      // ACPI placeholder leaking through
                if (!double.IsNaN(c) && (double.IsNaN(best) || c > best)) best = c;
            }
            return best;
        }
    }

    // 1 try of 1 sensor: a temperature, or NaN and the reason there is none. With a temperature, Why names the better
    // sensors that failed (empty when the first one works).
    public struct TempTry
    {
        public double TempC;
        public string Source, Why;
        public static TempTry Ok(double tempC, string source) { TempTry r; r.TempC = tempC; r.Source = source; r.Why = ""; return r; }
        public static TempTry No(string why) { TempTry r; r.TempC = double.NaN; r.Source = ""; r.Why = why; return r; }
    }

    // The sensors in order of preference. The first one that gives a value wins; one that fails is tried again every
    // minute, so a sensor that comes back later (also a better one than the sensor in use) is picked up by itself.
    // While no sensor gives a value, all are tried every 10 s: a first read that fails at start or after sleep, or a
    // zone that hasn't moved yet, doesn't cost a minute.
    public sealed class TempSources
    {
        public const long RetryMs = 60000, BlankRetryMs = 10000;
        public const long GraceMs = 10000;       // a sensor that worked this recently is tried again at once
        readonly string[] names;
        readonly Func<TempTry>[] reads;
        readonly long[] lastTry, lastGood;
        readonly string[] why;
        long anyGood = long.MinValue;

        public TempSources(string[] names, Func<TempTry>[] reads)
        {
            this.names = names; this.reads = reads;
            lastTry = new long[reads.Length]; lastGood = new long[reads.Length]; why = new string[reads.Length];
            for (int i = 0; i < reads.Length; i++) { lastTry[i] = long.MinValue; lastGood[i] = long.MinValue; why[i] = ""; }
        }

        static bool Recent(long at, long nowMs) { return at != long.MinValue && nowMs - at < GraceMs; }

        // No value: Why names every sensor and its reason. Why is empty while the last value is under 10 s old, so
        // 1 missed read doesn't replace a good value.
        public TempTry Read(long nowMs)
        {
            long wait = Recent(anyGood, nowMs) ? RetryMs : BlankRetryMs;
            for (int i = 0; i < reads.Length; i++)
            {
                if (lastTry[i] != long.MinValue && nowMs - lastTry[i] < wait && !Recent(lastGood[i], nowMs)) continue;
                lastTry[i] = nowMs;
                TempTry r;
                try { r = reads[i](); }
                catch (Exception e) { r = TempTry.No(e.GetType().Name); }
                if (!double.IsNaN(r.TempC)) { lastGood[i] = nowMs; anyGood = nowMs; why[i] = ""; r.Why = Reasons(i); return r; }
                why[i] = r.Why;
            }
            return TempTry.No(Recent(anyGood, nowMs) ? "" : Reasons(reads.Length));
        }

        // "Intel class: missing (0x80041010) · Windows zone: none" for the first sensors that failed.
        string Reasons(int count)
        {
            List<string> all = new List<string>();
            for (int i = 0; i < count; i++) if (why[i].Length > 0) all.Add(names[i] + ": " + why[i]);
            return string.Join(" · ", all.ToArray());
        }
    }

    // Which ACPI zones have moved by 0.1 deg C or more: one that never moves is a placeholder, not a sensor.
    public sealed class ZoneMoves
    {
        readonly Dictionary<string, double[]> seen = new Dictionary<string, double[]>();   // lowest, highest

        // Returns the zones that haven't moved yet.
        public ICollection<string> Still(IDictionary<string, double> tempsC)
        {
            List<string> still = new List<string>();
            foreach (KeyValuePair<string, double> kv in tempsC)
            {
                double[] h;
                if (!seen.TryGetValue(kv.Key, out h)) { h = new double[] { kv.Value, kv.Value }; seen[kv.Key] = h; }
                h[0] = Math.Min(h[0], kv.Value); h[1] = Math.Max(h[1], kv.Value);
                if (h[1] - h[0] < 0.1) still.Add(kv.Key);
            }
            return still;
        }
    }

    // A driver's WMI data block, read by its id. It needs no class in root\wmi, only the running driver.
    public static class WmiBlock
    {
        const uint FlagAllData = 0x1, FlagFixedSize = 0x10, FlagTooSmall = 0x20;
        const int HeaderBytes = 60, ErrorInsufficientBuffer = 122, MaxBytes = 1 << 20;

        [DllImport("advapi32.dll")] static extern int WmiOpenBlock(ref Guid id, uint access, out IntPtr handle);
        [DllImport("advapi32.dll", EntryPoint = "WmiQueryAllDataW")] static extern int WmiQueryAllData(IntPtr handle, ref int bytes, byte[] buffer);
        [DllImport("advapi32.dll")] static extern int WmiCloseBlock(IntPtr handle);

        // Returns 0 and the first field of every instance, or the Windows error code (5 = no rights, 4200 = no driver
        // offers this block).
        public static int Read(Guid id, out List<double> firstFields)
        {
            firstFields = new List<double>();
            IntPtr h;
            int rc = WmiOpenBlock(ref id, 1, out h);   // 1 = WMIGUID_QUERY
            if (rc != 0) return rc;
            try
            {
                int size = 4096;
                for (int attempt = 0; attempt < 5; attempt++)
                {
                    byte[] b = new byte[size];
                    int got = size;
                    rc = WmiQueryAllData(h, ref got, b);
                    if (rc == 0) { firstFields = FirstFields(b, got); return 0; }
                    if (rc != ErrorInsufficientBuffer || got > MaxBytes) return rc;
                    size = Math.Max(got, size * 2);
                }
                return rc;
            }
            finally { WmiCloseBlock(h); }
        }

        // The first unsigned 32-bit field of every instance in a chain of WNODE_ALL_DATA records (wmistr.h).
        // Everything outside the buffer is skipped.
        public static List<double> FirstFields(byte[] b, int length)
        {
            List<double> r = new List<double>();
            long total = Math.Min(length, b.Length), node = 0;
            while (node + HeaderBytes <= total)
            {
                long end = Math.Min(total, node + U32(b, node)), next = U32(b, node + 12);
                uint flags = U32(b, node + 44);
                if ((flags & FlagAllData) != 0 && (flags & FlagTooSmall) == 0)
                {
                    long data = U32(b, node + 48), count = U32(b, node + 52);
                    bool same = (flags & FlagFixedSize) != 0;
                    if (node + HeaderBytes + (same ? 4 : count * 8) > end) count = 0;   // a damaged count
                    for (long i = 0; i < count; i++)
                    {
                        long entry = node + HeaderBytes + (same ? 0 : i * 8);
                        long size = U32(b, same ? entry : entry + 4);
                        long at = node + (same ? data + i * ((size + 7) & ~7L) : U32(b, entry));   // instances start on 8 bytes
                        if (size < 4 || at < node + HeaderBytes + 4 || at + 4 > end) { if (same) break; continue; }
                        r.Add(U32(b, at));
                    }
                }
                if (next == 0) break;
                node += next;
            }
            return r;
        }

        static uint U32(byte[] b, long at) { return BitConverter.ToUInt32(b, (int)at); }
    }

    public static class HelperFile
    {
        public const int MaxAgeSec = 15;
        const string FileName = "cpu-temp.txt";

        public static string Dir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "HWWidget"); } }
        public static string FilePath { get { return Path.Combine(Dir, FileName); } }

        public static long UnixMs(DateTime utc) { return (long)(utc - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }

        static string Clean(string text) { return (text ?? "").Replace("|", "/").Replace("\r", " ").Replace("\n", " "); }

        public static string Format(long unixMs, double tempC, string source)
        {
            return string.Format(CultureInfo.InvariantCulture, "1|{0}|{1:0.0}|{2}", unixMs, tempC, Clean(source));
        }

        // A reading from a lower choice also says why the better sensors failed.
        public static string Format(long unixMs, double tempC, string source, string why)
        {
            return Format(unixMs, tempC, source) + (string.IsNullOrEmpty(why) ? "" : "|" + Clean(why));
        }

        // No temperature: the value stays empty, which every widget version reads as "no reading", and the reason follows.
        public static string FormatWhy(long unixMs, string why)
        {
            return string.Format(CultureInfo.InvariantCulture, "1|{0}||{1}", unixMs, Clean(why));
        }

        // Why the better sensors failed, for a line with a temperature ("" when the first sensor works).
        public static string Note(string text)
        {
            string[] p = (text ?? "").Trim().Split('|');
            return p.Length > 4 && p[2].Length > 0 ? p[4] : "";
        }

        // Why the card has no CPU temperature, from the helper's file (null: no file that counts).
        public static string Hint(bool installed, string text, long nowUnixMs)
        {
            if (!installed) return "Right-click and choose Enable CPU temperature";
            const string waiting = "Temperature helper installed, waiting for a reading";
            string[] p = (text ?? "").Trim().Split(new char[] { '|' }, 4);
            long at;
            if (p.Length < 3 || p[0] != "1" || !long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out at)) return waiting;
            if (at <= 0 || at > nowUnixMs + 5000) return waiting;
            if (nowUnixMs - at > MaxAgeSec * 1000L)
                return "The temperature helper gave nothing since " + new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(at).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) +
                    ": right-click, remove it and enable it again";
            return p[2].Length == 0 && p.Length > 3 && p[3].Length > 0 ? "No CPU temperature · " + p[3] : waiting;
        }

        // Returns NaN unless the line is well-formed, fresh and plausible.
        public static double Parse(string text, long nowUnixMs, out string source)
        {
            source = "";
            if (string.IsNullOrEmpty(text)) return double.NaN;
            string[] p = text.Trim().Split('|');
            long at; double t;
            if (p.Length < 3 || p[0] != "1") return double.NaN;
            if (!long.TryParse(p[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out at)) return double.NaN;
            if (!double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out t)) return double.NaN;
            long age = nowUnixMs - at;
            if (age < -5000 || age > MaxAgeSec * 1000L) return double.NaN;
            if (t < 10 || t > 115) return double.NaN;
            source = p.Length > 3 ? p[3] : "";
            return t;
        }

        // Only Administrators or SYSTEM may own the helper's data folder; the installer sets Administrators.
        internal static bool OwnerTrusted(SecurityIdentifier owner)
        {
            return owner != null && (owner.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) || owner.IsWellKnown(WellKnownSidType.LocalSystemSid));
        }

        // A plain folder (not a link to another place) whose owner is Administrators or SYSTEM.
        internal static bool AdminOwned(string dir)
        {
            try
            {
                DirectoryInfo di = new DirectoryInfo(dir);
                if (!di.Exists || (di.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                return OwnerTrusted(di.GetAccessControl(AccessControlSections.Owner).GetOwner(typeof(SecurityIdentifier)) as SecurityIdentifier);
            }
            catch { return false; }
        }

        // note: why the better sensors failed; without a temperature, why there is none.
        public static double Read(out string source, out string note)
        {
            bool installed = HelperSetup.Installed;
            string text = TextFrom(Dir, installed);
            long now = UnixMs(DateTime.UtcNow);
            double t = Parse(text, now, out source);
            note = double.IsNaN(t) ? Hint(installed, text, now) : Note(text);
            return t;
        }

        // The reading counts only while the helper is installed and its folder is admin-owned.
        internal static double ReadFrom(string dir, bool installed, long nowUnixMs, out string source)
        {
            return Parse(TextFrom(dir, installed), nowUnixMs, out source);
        }

        internal static string TextFrom(string dir, bool installed)
        {
            if (!installed || !AdminOwned(dir)) return null;
            try
            {
                string path = Path.Combine(dir, FileName);
                if (!File.Exists(path)) return null;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader r = new StreamReader(fs, Encoding.UTF8)) return r.ReadToEnd();
            }
            catch { return null; }
        }
    }

    // ------------------------------------------------------------------ the elevated loop (runs as SYSTEM)
    public static class SensorHelper
    {
        // Single-instance lock: a file in the admin-only data folder that only SYSTEM and Administrators may open, so
        // no other process can take it first (a Global\ named object can be created by any user while we are stopped).
        // Returns null when another copy holds it or the folder is missing.
        public static FileStream TryLock(string dir)
        {
            try
            {
                FileSecurity sec = new FileSecurity();
                sec.SetAccessRuleProtection(true, false);
                sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
                sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, AccessControlType.Allow));
                return new FileStream(Path.Combine(dir, "helper.lock"), FileMode.OpenOrCreate, FileSystemRights.ReadData | FileSystemRights.WriteData,
                    FileShare.None, 1, FileOptions.DeleteOnClose, sec);
            }
            catch { return null; }
        }

        const string IntelSource = "Intel Dynamic Tuning (hottest sensor)";
        // The Intel driver's data block behind EsifDeviceInformation; its first field is the temperature.
        static readonly Guid IntelBlock = new Guid("AB27DB29-DB25-42E6-A3E7-28BD46BDB999");
        static readonly ZoneMoves zoneMoves = new ZoneMoves();

        public static int Run()
        {
            string dir = HelperFile.Dir;
            using (FileStream single = TryLock(dir))
            {
                if (single == null) return 1;
                TempSources sources = new TempSources(new string[] { "Intel class", "Intel driver", "Windows zone" }, new Func<TempTry>[] { ReadIntelClass, ReadIntelBlock, ReadZones });
                Stopwatch clock = Stopwatch.StartNew();
                while (true)
                {
                    try
                    {
                        TempTry r = sources.Read(clock.ElapsedMilliseconds);
                        long at = HelperFile.UnixMs(DateTime.UtcNow);
                        if (!double.IsNaN(r.TempC)) Save(dir, HelperFile.Format(at, r.TempC, r.Source, r.Why));
                        else if (r.Why.Length > 0) Save(dir, HelperFile.FormatWhy(at, r.Why));
                    }
                    catch { }
                    Thread.Sleep(2000);
                }
            }
        }

        static void Save(string dir, string line)
        {
            if (!Directory.Exists(dir)) return;
            string tmp = HelperFile.FilePath + ".tmp";
            File.WriteAllText(tmp, line, new UTF8Encoding(false));
            if (File.Exists(HelperFile.FilePath)) File.Replace(tmp, HelperFile.FilePath, null);
            else File.Move(tmp, HelperFile.FilePath);
        }

        internal static System.Management.ManagementObjectSearcher NewSearcher(string wql)
        {
            return WmiLimits.Searcher(WmiLimits.Scope(@"root\wmi"), wql);
        }

        // Runs 1 query in root\wmi and gives each object to add; returns "" or the reason it failed.
        static string Query(string wql, Action<System.Management.ManagementObject> add)
        {
            try
            {
                using (System.Management.ManagementObjectSearcher s = NewSearcher(wql))
                using (System.Management.ManagementObjectCollection res = s.Get())
                    foreach (System.Management.ManagementObject o in res) try { add(o); } catch { }
                return "";
            }
            catch (System.Management.ManagementException e) { return ClassWhy((uint)e.ErrorCode); }
            catch (Exception e) { return e.GetType().Name; }
        }

        internal static string ClassWhy(uint code)
        {
            return (code == 0x80041010 ? "missing" : code == 0x8004100C ? "not supported" : code == 0x80041003 ? "access denied" : code == 0x00040004 ? "timed out" : "error") + " (0x" + code.ToString("X8") + ")";
        }

        internal static TempTry IntelTry(string failed, List<double> raw, string source)
        {
            double t = EsifPicker.Pick(raw);
            if (!double.IsNaN(t)) return TempTry.Ok(t, source);   // also when the query failed after some sensors answered
            return TempTry.No(failed.Length > 0 ? failed : "no live value from " + raw.Count + (raw.Count == 1 ? " sensor" : " sensors"));
        }

        static TempTry ReadIntelClass()
        {
            List<double> raw = new List<double>();
            string failed = Query("SELECT Temperature FROM EsifDeviceInformation", delegate(System.Management.ManagementObject o) { raw.Add(Convert.ToDouble(o["Temperature"], CultureInfo.InvariantCulture)); });
            return IntelTry(failed, raw, IntelSource);
        }

        static TempTry ReadIntelBlock()
        {
            List<double> raw;
            int rc = WmiBlock.Read(IntelBlock, out raw);
            return IntelTry(rc == 0 ? "" : BlockWhy(rc), raw, IntelSource);
        }

        internal static string BlockWhy(int rc) { return (rc == 4200 ? "no data" : rc == 5 ? "access denied" : "error") + " (" + rc.ToString(CultureInfo.InvariantCulture) + ")"; }

        static TempTry ReadZones()
        {
            Dictionary<string, double> zones = new Dictionary<string, double>();
            string failed = Query("SELECT InstanceName,CurrentTemperature FROM MSAcpi_ThermalZoneTemperature",
                delegate(System.Management.ManagementObject o) { zones[Convert.ToString(o["InstanceName"])] = Convert.ToDouble(o["CurrentTemperature"], CultureInfo.InvariantCulture) / 10.0 - 273.15; });
            return ZoneTry(failed, zones, zoneMoves.Still(zones));
        }

        // A zone counts only after it has moved: a fixed value is a placeholder.
        internal static TempTry ZoneTry(string failed, IDictionary<string, double> zones, ICollection<string> still)
        {
            string pick = ZonePicker.Pick(zones, still);
            if (pick != null) return TempTry.Ok(Math.Round(zones[pick], 1), "ACPI thermal zone " + ZonePicker.Short(pick));
            return TempTry.No(failed.Length > 0 ? failed : zones.Count == 0 ? "none" : "no real sensor, only a fixed value");
        }
    }

    // ------------------------------------------------------------------ install / remove (needs elevation)
    public static class HelperSetup
    {
        public const string TaskName = "HW Widget CPU temperature helper";
        static string BinDir { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "HWWidget"); } }
        static string BinPath { get { return Path.Combine(BinDir, "HWWidgetSensor.exe"); } }
        // The task definition is written beside the helper exe and deleted after schtasks reads it.
        internal static string TaskXmlPath { get { return Path.Combine(BinDir, "task.xml"); } }

        public static bool Installed { get { try { return File.Exists(BinPath); } catch { return false; } } }

        // Starts this exe elevated with the given verb (1 UAC prompt) and waits; returns false when declined or failed.
        public static bool RunElevated(string verb)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Process.GetCurrentProcess().MainModule.FileName, verb);
                psi.Verb = "runas"; psi.UseShellExecute = true; psi.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(psi)) { p.WaitForExit(); return p.ExitCode == 0; }
            }
            catch { return false; }
        }

        static bool IsElevated()
        {
            try { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
            catch { return false; }
        }

        static int Schtasks(string args)
        {
            ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args);
            psi.UseShellExecute = false; psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi)) { p.WaitForExit(30000); return p.HasExited ? p.ExitCode : -1; }
        }

        static void StopHelper()
        {
            Schtasks("/End /TN \"" + TaskName + "\"");
            foreach (Process p in Process.GetProcessesByName("HWWidgetSensor"))
                try { p.Kill(); p.WaitForExit(3000); } catch { }
        }

        // Recreates the data folder with exactly these rules, owned by Administrators. CreateDirectory keeps the
        // rules and owner of a folder that already exists, so they are set again afterwards, and anything found
        // inside is removed without following links.
        static bool MakeDataDir(DirectorySecurity sec)
        {
            string dir = HelperFile.Dir;
            try
            {
                RemoveNoFollow(dir);
                Directory.CreateDirectory(dir, sec);
                DirectoryInfo di = new DirectoryInfo(dir);
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0) return false;
                sec.SetOwner(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null));
                di.SetAccessControl(sec);
                foreach (FileSystemInfo e in di.GetFileSystemInfos()) RemoveNoFollow(e.FullName);
                return di.GetFileSystemInfos().Length == 0;
            }
            catch (Exception) { return false; }
        }

        static void RemoveNoFollow(string path)
        {
            if (!File.Exists(path) && !Directory.Exists(path)) return;
            FileAttributes a = File.GetAttributes(path);
            if ((a & FileAttributes.Directory) == 0) { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); }
            else if ((a & FileAttributes.ReparsePoint) != 0) Directory.Delete(path, false);   // the link only
            else
            {
                foreach (FileSystemInfo e in new DirectoryInfo(path).GetFileSystemInfos()) RemoveNoFollow(e.FullName);
                Directory.Delete(path, false);
            }
        }

        public static int Install()
        {
            if (!IsElevated()) return 5;
            StopHelper();
            // A failed install also removes the task: one left from an earlier install would point at a removed exe,
            // and Uninstall no longer sees a helper without its exe.
            return CopyThen(Process.GetCurrentProcess().MainModule.FileName, BinDir, BinPath, Register, delegate { Schtasks("/Delete /F /TN \"" + TaskName + "\""); });
        }

        // Copies the helper exe into its folder, then runs the steps that register it. When a step fails, undo runs and
        // the copy goes again, so Installed stays false and the menu offers Enable again.
        internal static int CopyThen(string source, string dir, string exe, Func<int> steps) { return CopyThen(source, dir, exe, steps, null); }

        internal static int CopyThen(string source, string dir, string exe, Func<int> steps, Action undo)
        {
            Directory.CreateDirectory(dir);
            File.Copy(source, exe, true);
            int rc = -1;
            try { rc = steps(); }
            finally
            {
                if (rc != 0)
                {
                    if (undo != null) try { undo(); } catch { }
                    RemoveCopy(exe, dir);
                }
            }
            return rc;
        }

        // Deletes the copied exe, and its folder when nothing else is left in it.
        internal static void RemoveCopy(string exe, string dir)
        {
            try { if (File.Exists(exe)) File.Delete(exe); } catch { }
            try { if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length == 0) Directory.Delete(dir, false); } catch { }
        }

        static int Register()
        {
            // Data folder: SYSTEM and Administrators write, everyone else only reads (no planted links or fake values).
            DirectorySecurity sec = new DirectorySecurity();
            sec.SetAccessRuleProtection(true, false);
            InheritanceFlags inh = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
            sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl, inh, PropagationFlags.None, AccessControlType.Allow));
            sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), FileSystemRights.FullControl, inh, PropagationFlags.None, AccessControlType.Allow));
            sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute, inh, PropagationFlags.None, AccessControlType.Allow));
            sec.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null), FileSystemRights.ReadAndExecute, inh, PropagationFlags.None, AccessControlType.Allow));
            if (!MakeDataDir(sec)) return 6;

            string xml = TaskXmlPath;
            File.WriteAllText(xml, TaskXml(BinPath), Encoding.Unicode);
            int rc = Schtasks("/Create /F /TN \"" + TaskName + "\" /XML \"" + xml + "\"");
            try { File.Delete(xml); } catch { }
            if (rc != 0) return 3;
            return Schtasks("/Run /TN \"" + TaskName + "\"") == 0 ? 0 : 4;
        }

        public static int Uninstall()
        {
            if (!IsElevated()) return 5;
            StopHelper();
            Schtasks("/Delete /F /TN \"" + TaskName + "\"");
            try { if (Directory.Exists(BinDir)) Directory.Delete(BinDir, true); } catch { }
            try { if (Directory.Exists(HelperFile.Dir)) Directory.Delete(HelperFile.Dir, true); } catch { }
            return 0;
        }

        static string TaskXml(string exe)
        {
            string e = System.Security.SecurityElement.Escape(exe);
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
"<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
"  <RegistrationInfo><Description>Reads the CPU temperature for HW Widget (admin-only sensors). Remove with the widget's menu or Uninstall HW Widget (Windows).cmd.</Description></RegistrationInfo>\r\n" +
"  <Triggers><BootTrigger><Enabled>true</Enabled></BootTrigger></Triggers>\r\n" +
"  <Principals><Principal id=\"Author\"><UserId>S-1-5-18</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n" +
"  <Settings>\r\n" +
"    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
"    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
"    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
"    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
"    <StartWhenAvailable>true</StartWhenAvailable>\r\n" +
"    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>\r\n" +
"    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n" +
"    <Enabled>true</Enabled>\r\n" +
"    <Hidden>false</Hidden>\r\n" +
"    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>\r\n" +
"    <Priority>7</Priority>\r\n" +
"    <RestartOnFailure><Interval>PT1M</Interval><Count>999</Count></RestartOnFailure>\r\n" +
"  </Settings>\r\n" +
"  <Actions Context=\"Author\"><Exec><Command>\"" + e + "\"</Command><Arguments>--sensor-helper</Arguments></Exec></Actions>\r\n" +
"</Task>\r\n";
        }
    }
}
