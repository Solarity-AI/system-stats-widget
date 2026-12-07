// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - the hover card's details: the busiest processes (CPU, memory, GPU, data read, connections),
// per-core CPU, drives and the hottest sensors.
// C# 5 only. Read only while the card is open, so the closed pill costs nothing extra.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HwWidget
{
    public sealed class TopProc
    {
        public string Name = "";
        public double Value;
        public TopProc() { }
        public TopProc(string name, double value) { Name = name; Value = value; }
    }

    // Pure helpers, unit-tested by the self-test.
    public static class TopList
    {
        public const int Count = 5;

        // PDH names a second copy of a program "chrome#1": every copy counts as the program.
        public static string BaseName(string instance)
        {
            string n = (instance ?? "").Trim();
            int h = n.LastIndexOf('#');
            if (h > 0)
            {
                bool digits = h < n.Length - 1;
                for (int i = h + 1; i < n.Length; i++) if (!char.IsDigit(n[i])) digits = false;
                if (digits) n = n.Substring(0, h);
            }
            if (n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
            return n;
        }

        static bool Skip(string name)
        {
            return name.Length == 0 || name.Equals("_Total", StringComparison.OrdinalIgnoreCase) || name.Equals("Idle", StringComparison.OrdinalIgnoreCase);
        }

        // The n biggest programs: copies merged by name, each value divided by `div` (CPU time is per core),
        // values under `min` dropped, then sorted biggest first (ties by name, so the order never flickers).
        public static TopProc[] Top(IDictionary<string, double> perInstance, int n, double min, double div)
        {
            Dictionary<string, double> byName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> shown = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, double> kv in perInstance)
            {
                if (double.IsNaN(kv.Value) || double.IsInfinity(kv.Value)) continue;
                string b = BaseName(kv.Key);
                if (Skip(b)) continue;
                double prev;
                byName[b] = (byName.TryGetValue(b, out prev) ? prev : 0) + kv.Value / (div > 0 ? div : 1);
                if (!shown.ContainsKey(b)) shown[b] = b;
            }
            List<TopProc> list = new List<TopProc>();
            foreach (KeyValuePair<string, double> kv in byName) if (kv.Value >= min) list.Add(new TopProc(shown[kv.Key], kv.Value));
            list.Sort(delegate(TopProc a, TopProc b)
            {
                int c = b.Value.CompareTo(a.Value);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
            return list.ToArray();
        }

        // The hottest sensors: biggest first, ties by name; names are kept as they are (no "#1" merging).
        public static TopProc[] Hottest(IDictionary<string, double> tempsC, int n)
        {
            List<TopProc> list = new List<TopProc>();
            foreach (KeyValuePair<string, double> kv in tempsC)
                if (!double.IsNaN(kv.Value) && !double.IsInfinity(kv.Value) && !string.IsNullOrEmpty(kv.Key)) list.Add(new TopProc(kv.Key, kv.Value));
            list.Sort(delegate(TopProc a, TopProc b)
            {
                int c = b.Value.CompareTo(a.Value);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.Ordinal);
            });
            if (list.Count > n) list.RemoveRange(n, list.Count - n);
            return list.ToArray();
        }

        // "Processor Information(*)" instances are "group,core" ("0,3"), plus "0,_Total" and "_Total": the cores in order,
        // each 0-100 (Processor Utility can pass 100 on turbo).
        public static double[] Cores(IDictionary<string, double> perInstance)
        {
            List<KeyValuePair<long, double>> list = new List<KeyValuePair<long, double>>();
            foreach (KeyValuePair<string, double> kv in perInstance)
            {
                string[] parts = (kv.Key ?? "").Split(',');
                int grp, idx;
                if (parts.Length != 2 || !int.TryParse(parts[0], out grp) || !int.TryParse(parts[1], out idx) || double.IsNaN(kv.Value)) continue;
                list.Add(new KeyValuePair<long, double>((long)grp * 4096 + idx, Math.Max(0, Math.Min(100, kv.Value))));
            }
            list.Sort(delegate(KeyValuePair<long, double> a, KeyValuePair<long, double> b) { return a.Key.CompareTo(b.Key); });
            double[] res = new double[list.Count];
            for (int i = 0; i < res.Length; i++) res[i] = list[i].Value;
            return res;
        }

        // Programs by open connections: established TCP connections and UDP endpoints per process id, merged by name.
        // System (pid 4) keeps its name; pid 0 (the idle process, closed connections in TIME_WAIT) is skipped.
        public static TopProc[] ByConnections(IDictionary<int, int> perPid, Func<int, string> nameOf, int n)
        {
            Dictionary<string, double> byName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<int, int> kv in perPid)
            {
                if (kv.Key <= 0 || kv.Value <= 0) continue;
                string name = kv.Key == 4 ? "System" : nameOf(kv.Key);
                double prev;
                byName[name] = (byName.TryGetValue(name, out prev) ? prev : 0) + kv.Value;
            }
            return Top(byName, n, 1, 1);
        }

        // Which drive letters a PhysicalDisk instance covers: "0 C:" -> C:, "1 D: E:" -> D: and E:.
        public static List<string> Letters(string instance)
        {
            List<string> res = new List<string>();
            foreach (string part in (instance ?? "").Split(' '))
                if (part.Length == 2 && part[1] == ':' && char.IsLetter(part[0])) res.Add(part.ToUpperInvariant());
            return res;
        }

        // GPU Engine instances look like "pid_1234_luid_0x00000000_0x0000D1B7_phys_0_eng_3_engtype_3D".
        // Per adapter and process: each engine summed, then the busiest engine (Task Manager's GPU column).
        public static Dictionary<string, Dictionary<int, double>> GpuByPid(IDictionary<string, double> engines)
        {
            Dictionary<string, Dictionary<string, double>> perEngine = new Dictionary<string, Dictionary<string, double>>();
            foreach (KeyValuePair<string, double> kv in engines)
            {
                string k = kv.Key;
                if (!k.StartsWith("pid_", StringComparison.OrdinalIgnoreCase)) continue;
                int l = k.IndexOf("_luid_", StringComparison.OrdinalIgnoreCase);
                int ph = k.IndexOf("_phys", StringComparison.OrdinalIgnoreCase);
                int e = k.IndexOf("_eng_", StringComparison.OrdinalIgnoreCase);
                int pid;
                if (l < 0 || ph < l || e < 0 || !int.TryParse(k.Substring(4, l - 4), out pid) || pid <= 0) continue;
                string luid = k.Substring(l + 6, ph - l - 6).ToUpperInvariant().Replace("0X", "0x");
                int t = k.IndexOf("_engtype", e, StringComparison.OrdinalIgnoreCase);
                string eng = t < 0 ? k.Substring(e) : k.Substring(e, t - e);
                string key = luid + "|" + pid;
                Dictionary<string, double> d;
                if (!perEngine.TryGetValue(key, out d)) { d = new Dictionary<string, double>(); perEngine[key] = d; }
                double prev;
                d[eng] = (d.TryGetValue(eng, out prev) ? prev : 0) + kv.Value;
            }
            Dictionary<string, Dictionary<int, double>> res = new Dictionary<string, Dictionary<int, double>>();
            foreach (KeyValuePair<string, Dictionary<string, double>> kv in perEngine)
            {
                int bar = kv.Key.IndexOf('|');
                string luid = kv.Key.Substring(0, bar);
                int pid = int.Parse(kv.Key.Substring(bar + 1));
                double max = 0;
                foreach (double v in kv.Value.Values) if (v > max) max = v;
                Dictionary<int, double> byPid;
                if (!res.TryGetValue(luid, out byPid)) { byPid = new Dictionary<int, double>(); res[luid] = byPid; }
                byPid[pid] = Math.Min(100, max);
            }
            return res;
        }
    }

    // Per-process counters on a PDH query of their own, collected only while the card is open.
    internal sealed class ProcSampler : IDisposable
    {
        IntPtr query, cCpu, cMem, cRead, cCores;
        List<DriveUse> drives; long drivesAt = -1;   // free space changes slowly: read every 30 s
        bool primed;
        readonly int cores = Math.Max(1, Environment.ProcessorCount);
        readonly Dictionary<int, string> names = new Dictionary<int, string>();
        int gpuCalls;

        public ProcSampler()
        {
            try
            {
                if (Pdh.PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
                cCpu = Add(@"\Process(*)\% Processor Time");
                cMem = Add(@"\Process(*)\Working Set - Private");
                cRead = Add(@"\Process(*)\IO Read Bytes/sec");
                cCores = Add(@"\Processor Information(*)\% Processor Utility");
                if (cCores == IntPtr.Zero) cCores = Add(@"\Processor Information(*)\% Processor Time");
            }
            catch { query = IntPtr.Zero; }
        }

        IntPtr Add(string path)
        {
            IntPtr c;
            try { return Pdh.PdhAddEnglishCounterW(query, path, IntPtr.Zero, out c) == 0 ? c : IntPtr.Zero; }
            catch { return IntPtr.Zero; }
        }

        // The card was closed: the next reading only primes the rates, so they never average over the closed time.
        public void Pause() { primed = false; }

        // True when this call only primed the rate counters, so the caller should read again soon.
        // all: also every program for the "Show all programs" window (s.AllProcs).
        public bool Sample(HwSnapshot s, bool all)
        {
            if (query == IntPtr.Zero) return false;
            try { Pdh.PdhCollectQueryData(query); } catch { return false; }
            Dictionary<string, double> mem = Pdh.ReadArray(cMem, Pdh.FMT_DOUBLE);
            s.TopRam = TopList.Top(mem, TopList.Count, 1, 1);
            if (!primed)
            {
                primed = true;
                if (all) s.AllProcs = ProcView.Merge(null, mem, null, cores);
                return true;
            }
            Dictionary<string, double> cpu = Pdh.ReadArray(cCpu, Pdh.FMT_DOUBLE | Pdh.FMT_NOCAP100), read = Pdh.ReadArray(cRead, Pdh.FMT_DOUBLE);
            s.TopCpu = TopList.Top(cpu, TopList.Count, 0.5, cores);
            s.TopRead = TopList.Top(read, TopList.Count, 1024, 1);
            if (all) s.AllProcs = ProcView.Merge(cpu, mem, read, cores);
            try { s.CorePercent = TopList.Cores(Pdh.ReadArray(cCores, Pdh.FMT_DOUBLE | Pdh.FMT_NOCAP100)); } catch { }
            try { s.TopConn = TopList.ByConnections(Connections.CountByPid(), NameOf, TopList.Count); } catch { }
            return false;
        }

        // Fixed drives: space from the file system every 30 s, active time from this reading's PhysicalDisk counters.
        public List<DriveUse> Drives(Dictionary<string, double> busyByDisk)
        {
            long now = Environment.TickCount;
            if (drives == null || drivesAt < 0 || now - drivesAt > 30000 || now < drivesAt)
            {
                List<DriveUse> list = new List<DriveUse>();
                foreach (System.IO.DriveInfo d in System.IO.DriveInfo.GetDrives())
                {
                    try
                    {
                        if (d.DriveType != System.IO.DriveType.Fixed || !d.IsReady) continue;
                        DriveUse u = new DriveUse();
                        u.Name = d.Name.TrimEnd('\\');
                        u.Label = d.VolumeLabel ?? "";
                        double gb = 1024.0 * 1024 * 1024;
                        u.TotalGB = d.TotalSize / gb; u.UsedGB = (d.TotalSize - d.TotalFreeSpace) / gb;
                        list.Add(u);
                    }
                    catch { }
                }
                drives = list; drivesAt = now;
            }
            List<DriveUse> res = new List<DriveUse>();
            foreach (DriveUse d0 in drives)
            {
                DriveUse u = new DriveUse();
                u.Name = d0.Name; u.Label = d0.Label; u.UsedGB = d0.UsedGB; u.TotalGB = d0.TotalGB;
                foreach (KeyValuePair<string, double> kv in busyByDisk)
                    if (TopList.Letters(kv.Key).Contains(u.Name.ToUpperInvariant())) u.BusyPercent = kv.Value;
                res.Add(u);
            }
            return res;
        }

        // Fills each GPU's busiest processes from the GPU Engine counters the main sampler already read.
        public void SampleGpu(HwSnapshot s, IDictionary<string, double> engines)
        {
            Dictionary<string, Dictionary<int, double>> byLuid = TopList.GpuByPid(engines);
            if (++gpuCalls % 60 == 0 || names.Count > 1000) names.Clear();   // a reused process id gets its new name
            foreach (GpuInfo g in s.Gpus)
            {
                Dictionary<int, double> byPid;
                if (!byLuid.TryGetValue(g.Luid, out byPid)) { g.Top = new TopProc[0]; continue; }
                Dictionary<string, double> byName = new Dictionary<string, double>();
                foreach (KeyValuePair<int, double> kv in byPid)
                {
                    if (kv.Value < 0.5) continue;
                    string n = NameOf(kv.Key);
                    double prev;
                    byName[n] = Math.Min(100, (byName.TryGetValue(n, out prev) ? prev : 0) + kv.Value);
                }
                g.Top = TopList.Top(byName, TopList.Count, 0.5, 1);
            }
            if (s.AllProcs == null) return;
            // Every program's GPU: its busiest adapter, as in Task Manager's GPU column.
            Dictionary<string, ProcRow> rows = new Dictionary<string, ProcRow>(StringComparer.OrdinalIgnoreCase);
            foreach (ProcRow r in s.AllProcs) rows[r.Name] = r;
            foreach (Dictionary<int, double> byPid in byLuid.Values)
            {
                Dictionary<string, double> byName = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                foreach (KeyValuePair<int, double> kv in byPid)
                {
                    string n = NameOf(kv.Key);
                    double prev;
                    byName[n] = Math.Min(100, (byName.TryGetValue(n, out prev) ? prev : 0) + kv.Value);
                }
                foreach (KeyValuePair<string, double> kv in byName)
                {
                    ProcRow r;
                    if (!rows.TryGetValue(kv.Key, out r)) continue;
                    r.Gpu = double.IsNaN(r.Gpu) ? kv.Value : Math.Max(r.Gpu, kv.Value);
                }
            }
            foreach (ProcRow r in s.AllProcs) if (double.IsNaN(r.Gpu)) r.Gpu = 0;
        }

        string NameOf(int pid)
        {
            string n;
            if (names.TryGetValue(pid, out n)) return n;
            try { using (Process p = Process.GetProcessById(pid)) n = p.ProcessName; } catch { n = "pid " + pid; }
            names[pid] = n;
            return n;
        }

        public void Dispose()
        {
            try { if (query != IntPtr.Zero) Pdh.PdhCloseQuery(query); } catch { }
            query = IntPtr.Zero;
        }
    }

    // Open connections per process from the IP Helper tables (no admin rights needed).
    public static class Connections
    {
        [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr table, ref int size, bool order, int af, int tableClass, uint reserved);
        [DllImport("iphlpapi.dll")] static extern uint GetExtendedUdpTable(IntPtr table, ref int size, bool order, int af, int tableClass, uint reserved);
        const int AF_INET = 2, AF_INET6 = 23, TCP_TABLE_OWNER_PID_ALL = 5, UDP_TABLE_OWNER_PID = 1;
        public const int Established = 5;

        // Row layouts (bytes): MIB_TCPROW_OWNER_PID 24 (state at 0, pid at 20), MIB_TCP6ROW_OWNER_PID 56 (state at 48,
        // pid at 52), MIB_UDPROW_OWNER_PID 12 (pid at 8), MIB_UDP6ROW_OWNER_PID 28 (pid at 24); each table starts with its row count.
        public static readonly int[][] Layouts = { new int[] { 24, 0, 20 }, new int[] { 56, 48, 52 }, new int[] { 12, -1, 8 }, new int[] { 28, -1, 24 } };

        // Counts a table's rows per pid: TCP rows only when established; UDP rows (stateOff -1) always.
        public static void Count(byte[] buf, int len, int rowSize, int stateOff, int pidOff, Dictionary<int, int> counts)
        {
            if (buf == null || len < 4) return;
            int n = BitConverter.ToInt32(buf, 0);
            for (int i = 0; i < n; i++)
            {
                int row = 4 + i * rowSize;
                if (row + rowSize > len) break;
                if (stateOff >= 0 && BitConverter.ToInt32(buf, row + stateOff) != Established) continue;
                int pid = BitConverter.ToInt32(buf, row + pidOff);
                int prev;
                counts[pid] = (counts.TryGetValue(pid, out prev) ? prev : 0) + 1;
            }
        }

        public static Dictionary<int, int> CountByPid()
        {
            Dictionary<int, int> counts = new Dictionary<int, int>();
            for (int k = 0; k < 4; k++)
            {
                bool tcp = k < 2; int af = k % 2 == 0 ? AF_INET : AF_INET6;
                byte[] b = Read(tcp, af);
                if (b != null) Count(b, b.Length, Layouts[k][0], Layouts[k][1], Layouts[k][2], counts);
            }
            return counts;
        }

        static byte[] Read(bool tcp, int af)
        {
            int size = 0;
            for (int attempt = 0; attempt < 3; attempt++)
            {
                IntPtr buf = size > 0 ? Marshal.AllocHGlobal(size) : IntPtr.Zero;
                try
                {
                    int want = size;
                    uint st = tcp ? GetExtendedTcpTable(buf, ref want, false, af, TCP_TABLE_OWNER_PID_ALL, 0) : GetExtendedUdpTable(buf, ref want, false, af, UDP_TABLE_OWNER_PID, 0);
                    if (st == 0 && buf != IntPtr.Zero)
                    {
                        byte[] res = new byte[want];
                        Marshal.Copy(buf, res, 0, want);
                        return res;
                    }
                    if (st != 122) return null;   // ERROR_INSUFFICIENT_BUFFER: try again with the size it asked for
                    size = want + 4096;
                }
                finally { if (buf != IntPtr.Zero) Marshal.FreeHGlobal(buf); }
            }
            return null;
        }
    }
}
