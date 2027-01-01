// SPDX-FileCopyrightText: 2026 Solarity AI LLC <https://solarityai.com>
// SPDX-License-Identifier: LicenseRef-Solarity-AI-Use
// HW Widget for Windows - hardware sampler.
// C# 5 only: compiled by the in-box .NET Framework compiler (csc.exe v4.x), no SDK, no admin rights.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace HwWidget
{
    public sealed class GpuInfo
    {
        public string Name = "";
        public string Luid = "";
        public double Percent = double.NaN;
        public double TempC = double.NaN;
        public double MemUsedGB = double.NaN;
        public bool Integrated;
        public TopProc[] Top;                      // busiest processes on this GPU; null while the card is closed
    }

    public sealed class HwSnapshot
    {
        public DateTime TakenUtc = DateTime.UtcNow;
        public string CpuName = "";
        public double CpuPercent = double.NaN;     // "% Processor Utility" (counts turbo, like Task Manager)
        public double CpuBusyPercent = double.NaN; // "% Processor Time": busy time without turbo; NaN when CpuPercent already is busy time
        public double CpuTempC = double.NaN;
        public string CpuTempSource = "";
        public string CpuTempHint = "";            // why there is no CPU temperature, or why a better sensor failed; shown in the card
        public double RamPercent = double.NaN;
        public double RamUsedGB = double.NaN;
        public double RamTotalGB = double.NaN;
        public double GpuPercent = double.NaN;
        public double GpuTempC = double.NaN;
        public string GpuName = "";
        public GpuInfo[] Gpus = new GpuInfo[0];
        public double DiskPercent = double.NaN;
        public double NetDownBps = double.NaN;
        public double NetUpBps = double.NaN;
        // Busiest processes, read only while the card is open; null = not read.
        public TopProc[] TopCpu, TopRam, TopRead;
        // Every program, read only while the "Show all programs" window is open; null = not read.
        public List<ProcRow> AllProcs;
        // Read only while the card is open; null = not read.
        public double[] CorePercent;               // per logical core, in Windows' order
        public List<DriveUse> Drives;              // fixed drives: space used and active time
        public List<NetAdapter> Adapters;          // physical adapters' receive and send rates
        public TopProc[] TopConn;                  // programs by open connections (TCP established + UDP endpoints)
        public TopProc[] Sensors;                  // the hottest temperature sensors, deg C, hottest first
    }

    public sealed class DriveUse
    {
        public string Name = "", Label = "";
        public double UsedGB = double.NaN, TotalGB = double.NaN, BusyPercent = double.NaN;
    }

    public sealed class NetAdapter
    {
        public string Name = "";
        public double DownBps = double.NaN, UpBps = double.NaN;
    }

    // ------------------------------------------------------------------ PDH (performance counters)
    internal static class Pdh
    {
        public const uint FMT_DOUBLE = 0x200, FMT_NOCAP100 = 0x8000;
        public const int MORE_DATA = unchecked((int)0x800007D2);

        [StructLayout(LayoutKind.Explicit)]
        public struct FmtValue { [FieldOffset(0)] public uint CStatus; [FieldOffset(8)] public double Value; }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] public static extern int PdhOpenQueryW(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] public static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] public static extern int PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] public static extern int PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out FmtValue value);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] public static extern int PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, out uint count, IntPtr buffer);
        [DllImport("pdh.dll")] public static extern int PdhCloseQuery(IntPtr query);

        public static double ReadOne(IntPtr counter, uint format)
        {
            if (counter == IntPtr.Zero) return double.NaN;
            FmtValue v;
            if (PdhGetFormattedCounterValue(counter, format, IntPtr.Zero, out v) != 0) return double.NaN;
            if (v.CStatus != 0 && v.CStatus != 1) return double.NaN;
            return v.Value;
        }

        // Every instance of a wildcard counter. PDH_FMT_COUNTERVALUE_ITEM_W is 24 bytes on x86 and x64:
        // name pointer (padded to 8), CStatus at 8, the double at 16.
        public static Dictionary<string, double> ReadArray(IntPtr counter, uint format)
        {
            Dictionary<string, double> res;
            TryReadArray(counter, format, out res);
            return res;
        }

        // False when PDH gave no data, so a caller can show "unknown" instead of 0. The instance list can grow
        // between the size query and the read (a new GPU engine instance), which returns MORE_DATA again:
        // retry with the new size instead of giving up.
        public static bool TryReadArray(IntPtr counter, uint format, out Dictionary<string, double> res)
        {
            res = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            if (counter == IntPtr.Zero) return false;
            uint size = 0, count;
            int st = PdhGetFormattedCounterArrayW(counter, format, ref size, out count, IntPtr.Zero);
            for (int attempt = 0; attempt < 3 && st == MORE_DATA && size > 0; attempt++)
            {
                IntPtr buf = Marshal.AllocHGlobal((int)size);
                try
                {
                    st = PdhGetFormattedCounterArrayW(counter, format, ref size, out count, buf);
                    if (st != 0) continue;
                    for (int i = 0; i < count; i++)
                    {
                        IntPtr item = new IntPtr(buf.ToInt64() + (long)i * 24);
                        uint cs = (uint)Marshal.ReadInt32(item, 8);
                        if (cs != 0 && cs != 1) continue;
                        double v = BitConverter.Int64BitsToDouble(Marshal.ReadInt64(item, 16));
                        string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(item)) ?? "";
                        double prev;
                        res[name] = res.TryGetValue(name, out prev) ? prev + v : v;
                    }
                    return true;
                }
                finally { Marshal.FreeHGlobal(buf); }
            }
            return false;
        }
    }

    // ------------------------------------------------------------------ D3DKMT (GPU names and temperature, no admin)
    internal static class Kmt
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct ADAPTERINFO { public uint hAdapter; public uint LuidLow; public int LuidHigh; public uint NumOfSources; public int bPrecisePresentRegionsPreferred; }
        [StructLayout(LayoutKind.Sequential)]
        public struct ENUMADAPTERS2 { public uint NumAdapters; public IntPtr pAdapters; }
        [StructLayout(LayoutKind.Sequential)]
        public struct QUERYADAPTERINFO { public uint hAdapter; public int Type; public IntPtr pPrivateDriverData; public uint PrivateDriverDataSize; }
        [StructLayout(LayoutKind.Sequential)]
        public struct CLOSEADAPTER { public uint hAdapter; }

        public const int TYPE_REGISTRYINFO = 8, TYPE_ADAPTERTYPE = 15, TYPE_PERFDATA = 62;

        [DllImport("gdi32.dll")] public static extern int D3DKMTEnumAdapters2(ref ENUMADAPTERS2 p);
        [DllImport("gdi32.dll")] public static extern int D3DKMTQueryAdapterInfo(ref QUERYADAPTERINFO p);
        [DllImport("gdi32.dll")] public static extern int D3DKMTCloseAdapter(ref CLOSEADAPTER p);

        public static bool Query(uint h, int type, IntPtr buf, int size)
        {
            QUERYADAPTERINFO q = new QUERYADAPTERINFO();
            q.hAdapter = h; q.Type = type; q.pPrivateDriverData = buf; q.PrivateDriverDataSize = (uint)size;
            return D3DKMTQueryAdapterInfo(ref q) == 0;
        }
    }

    // ------------------------------------------------------------------ NVML (NVIDIA temperature fallback)
    internal sealed class Nvml
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibraryW(string path);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr mod, string name);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int InitFn();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int HandleFn(uint index, out IntPtr device);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int TempFn(IntPtr device, int sensor, out uint temp);
        TempFn temp; IntPtr dev;

        public static Nvml TryOpen()
        {
            try
            {
                string[] paths = {
                    Environment.ExpandEnvironmentVariables(@"%SystemRoot%\System32\nvml.dll"),
                    Environment.ExpandEnvironmentVariables(@"%ProgramFiles%\NVIDIA Corporation\NVSMI\nvml.dll") };
                foreach (string p in paths)
                {
                    if (!System.IO.File.Exists(p)) continue;
                    IntPtr m = LoadLibraryW(p);
                    if (m == IntPtr.Zero) continue;
                    IntPtr fi = GetProcAddress(m, "nvmlInit_v2"), fh = GetProcAddress(m, "nvmlDeviceGetHandleByIndex_v2"), ft = GetProcAddress(m, "nvmlDeviceGetTemperature");
                    if (fi == IntPtr.Zero || fh == IntPtr.Zero || ft == IntPtr.Zero) continue;
                    InitFn init = (InitFn)Marshal.GetDelegateForFunctionPointer(fi, typeof(InitFn));
                    if (init() != 0) continue;
                    HandleFn h = (HandleFn)Marshal.GetDelegateForFunctionPointer(fh, typeof(HandleFn));
                    IntPtr d;
                    if (h(0, out d) != 0) continue;
                    Nvml n = new Nvml();
                    n.temp = (TempFn)Marshal.GetDelegateForFunctionPointer(ft, typeof(TempFn));
                    n.dev = d;
                    return n;
                }
            }
            catch { }
            return null;
        }

        public double TempC()
        {
            uint t;
            try { if (temp(dev, 0, out t) == 0 && t > 0 && t < 130) return t; } catch { }
            return double.NaN;
        }
    }

    // ------------------------------------------------------------------ thermal-zone choice (pure, unit-tested)
    public static class ZonePicker
    {
        static readonly string[] Bad = { "GFX", "GPU", "PCH", "SK", "BAT", "CHG", "CHR", "LOC", "EXT", "AMB", "WIF", "SSD", "MEM", "DIM", "FAN", "VR", "NVM", "DCK", "CHAR" };
        static readonly string[] Cpuish = { "CPU", "PROC", "PKG", "CORE" };

        public static string Short(string zone)
        {
            string z = (zone ?? "").Trim().ToUpperInvariant();
            int dot = z.LastIndexOf('.');
            return dot >= 0 ? z.Substring(dot + 1) : z;
        }

        static bool HasAny(string s, string[] parts) { foreach (string p in parts) if (s.Contains(p)) return true; return false; }

        // A reading a real sensor could give: 10-115 deg C and not the classic ACPI placeholder.
        public static bool Plausible(double t) { return !double.IsNaN(t) && t >= 10 && t <= 115 && Math.Abs(t - 27.85) >= 0.06; }

        // Readings in deg C; dead = zones known to be flat-lined. Returns the chosen zone name or null.
        public static string Pick(IDictionary<string, double> tempsC, ICollection<string> dead)
        {
            string best = null; double bestT = double.MinValue; bool bestCpu = false;
            foreach (KeyValuePair<string, double> kv in tempsC)
            {
                double t = kv.Value;
                if (!Plausible(t)) continue;      // incl. the classic ACPI placeholder (3010 dK / 300.95 K)
                if (dead != null && dead.Contains(kv.Key)) continue;
                string s = Short(kv.Key);
                bool cpu = HasAny(s, Cpuish);
                if (!cpu && HasAny(s, Bad)) continue;
                if (best == null || (cpu && !bestCpu) || (cpu == bestCpu && t > bestT)) { best = kv.Key; bestT = t; bestCpu = cpu; }
            }
            return best;
        }
    }

    // ------------------------------------------------------------------ the sampler
    public sealed class HwSampler : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX m);

        sealed class Adapter { public uint Handle; public string Luid; public string Name; public bool Integrated; public bool Software; }

        IntPtr query, cCpu, cCpuBusy, cGpu, cGpuMem, cZone, cDisk, cRx, cTx;
        readonly string cpuName;
        // Ages come from a monotonic clock: a wall-clock step back (time sync, manual change) can't freeze a re-read.
        static readonly System.Diagnostics.Stopwatch Mono = System.Diagnostics.Stopwatch.StartNew();
        static long NowMs() { return Mono.ElapsedMilliseconds; }
        const long LongAgo = -3600000;   // "never": an hour before the clock started
        List<Adapter> adapters = new List<Adapter>();
        long adaptersAt = LongAgo;
        readonly HashSet<string> ghostLuids = new HashSet<string>();
        Nvml nvml; int nvmlFails; long nvmlRetryAt = LongAgo;
        readonly Dictionary<string, double[]> zoneHist = new Dictionary<string, double[]>(); // min, max, firstSeenTicks
        readonly HashSet<string> deadZones = new HashSet<string>();
        object lhm; long lhmCheckAt = LongAgo, lhmReadAt = LongAgo; double lhmTemp = double.NaN; string lhmName = "";
        Dictionary<string, double> lhmAll = new Dictionary<string, double>();   // every temperature the hardware monitor has
        bool disposed;
        ProcSampler procs;

        // Set by the window while the hover card is open; the per-process counters are read only then.
        public volatile bool WantProcesses;
        // Set while the "Show all programs" window is open: every program, not only the busiest 3.
        public volatile bool WantAllProcesses;
        // True after a reading that only primed the per-process rates: read again in about 1 s.
        public bool QuickResample { get; private set; }

        public HwSampler()
        {
            try
            {
                if (Pdh.PdhOpenQueryW(null, IntPtr.Zero, out query) != 0) query = IntPtr.Zero;
                if (query != IntPtr.Zero)
                {
                    cCpu = Add(@"\Processor Information(_Total)\% Processor Utility");
                    if (cCpu == IntPtr.Zero) cCpu = Add(@"\Processor(_Total)\% Processor Time");
                    else cCpuBusy = Add(@"\Processor Information(_Total)\% Processor Time");   // shown beside Utility in the card
                    cGpu = Add(@"\GPU Engine(*)\Utilization Percentage");
                    cGpuMem = Add(@"\GPU Adapter Memory(*)\Dedicated Usage");
                    cZone = Add(@"\Thermal Zone Information(*)\High Precision Temperature");
                    cDisk = Add(@"\PhysicalDisk(*)\% Idle Time");
                    cRx = Add(@"\Network Interface(*)\Bytes Received/sec");
                    cTx = Add(@"\Network Interface(*)\Bytes Sent/sec");
                    Pdh.PdhCollectQueryData(query);
                }
            }
            catch { query = IntPtr.Zero; }
            cpuName = ReadCpuName();
        }

        IntPtr Add(string path)
        {
            IntPtr c;
            try { return Pdh.PdhAddEnglishCounterW(query, path, IntPtr.Zero, out c) == 0 ? c : IntPtr.Zero; }
            catch { return IntPtr.Zero; }
        }

        static string ReadCpuName()
        {
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    string s = k == null ? null : k.GetValue("ProcessorNameString") as string;
                    if (s != null) return System.Text.RegularExpressions.Regex.Replace(s.Trim(), @"\s+", " ");
                }
            }
            catch { }
            return "CPU";
        }

        public HwSnapshot Sample()
        {
            HwSnapshot s = new HwSnapshot();
            s.CpuName = cpuName;
            if (disposed) return s;
            try { if (query != IntPtr.Zero) Pdh.PdhCollectQueryData(query); } catch { }

            try
            {
                double c = Pdh.ReadOne(cCpu, Pdh.FMT_DOUBLE | Pdh.FMT_NOCAP100);
                if (!double.IsNaN(c)) s.CpuPercent = Math.Max(0, Math.Min(100, c));
                if (cCpuBusy != IntPtr.Zero)
                {
                    double b = Pdh.ReadOne(cCpuBusy, Pdh.FMT_DOUBLE);
                    if (!double.IsNaN(b)) s.CpuBusyPercent = Math.Max(0, Math.Min(100, b));
                }
            }
            catch { }

            try
            {
                MEMORYSTATUSEX m = new MEMORYSTATUSEX();
                m.dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
                if (GlobalMemoryStatusEx(ref m) && m.ullTotalPhys > 0)
                {
                    double gb = 1024.0 * 1024 * 1024;
                    s.RamTotalGB = m.ullTotalPhys / gb;
                    s.RamUsedGB = (m.ullTotalPhys - m.ullAvailPhys) / gb;
                    s.RamPercent = 100.0 * (m.ullTotalPhys - m.ullAvailPhys) / m.ullTotalPhys;
                }
            }
            catch { }

            Dictionary<string, double> gpuRaw = null;
            try { gpuRaw = SampleGpu(s); } catch { }
            QuickResample = false;
            if (WantProcesses)
            {
                try
                {
                    if (procs == null) procs = new ProcSampler();
                    QuickResample = procs.Sample(s, WantAllProcesses);
                    if (gpuRaw != null) procs.SampleGpu(s, gpuRaw);
                }
                catch { }
            }
            else if (procs != null) procs.Pause();
            try { SampleCpuTemp(s); } catch { }

            Dictionary<string, double> diskBusy = new Dictionary<string, double>();
            try
            {
                double busiest = double.NaN;
                foreach (KeyValuePair<string, double> kv in Pdh.ReadArray(cDisk, Pdh.FMT_DOUBLE | Pdh.FMT_NOCAP100))
                {
                    if (kv.Key == "_Total") continue;
                    double busy = Math.Max(0, Math.Min(100, 100 - kv.Value));
                    diskBusy[kv.Key] = busy;
                    if (double.IsNaN(busiest) || busy > busiest) busiest = busy;
                }
                s.DiskPercent = busiest;
            }
            catch { }

            try
            {
                Dictionary<string, double> rx = Pdh.ReadArray(cRx, Pdh.FMT_DOUBLE), tx = Pdh.ReadArray(cTx, Pdh.FMT_DOUBLE);
                s.NetDownBps = SumNet(rx);
                s.NetUpBps = SumNet(tx);
                if (WantProcesses) s.Adapters = Adapters(rx, tx);
            }
            catch { }
            if (WantProcesses && procs != null) try { s.Drives = procs.Drives(diskBusy); } catch { }
            s.TakenUtc = DateTime.UtcNow;
            return s;
        }

        internal static double SumNet(Dictionary<string, double> d)
        {
            if (d.Count == 0) return double.NaN;
            double sum = 0;
            foreach (KeyValuePair<string, double> kv in d) if (!VirtualNet(kv.Key)) sum += kv.Value;
            return sum;
        }

        internal static bool VirtualNet(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            // A VM's own "Microsoft Hyper-V Network Adapter" (Azure, Windows Sandbox) carries its traffic and counts;
            // the host's "Hyper-V Virtual Ethernet Adapter" repeats the physical adapter's traffic and stays out as virtual.
            return n.Contains("vethernet") || n.Contains("loopback") || n.Contains("isatap") ||
                n.Contains("teredo") || n.Contains("miniport") || n.Contains("virtual") || n.Contains("vpn") || n.Contains("wsl") ||
                // VPN tunnels (Tailscale, WireGuard, OpenVPN TAP, Wintun): their traffic also crosses the physical adapter.
                n.Contains("tunnel") || n.Contains("tap-") || n.Contains("wintun") || n.Contains("wireguard") || n.Contains("tailscale");
        }

        // The card's adapter lines: every counted (physical) adapter, busiest first, ties by name.
        internal static List<NetAdapter> Adapters(Dictionary<string, double> rx, Dictionary<string, double> tx)
        {
            List<NetAdapter> list = new List<NetAdapter>();
            foreach (KeyValuePair<string, double> kv in rx)
            {
                if (VirtualNet(kv.Key)) continue;
                double up0;
                if (IdleCopy(kv.Key) && kv.Value <= 0 && (!tx.TryGetValue(kv.Key, out up0) || up0 <= 0)) continue;
                NetAdapter a = new NetAdapter();
                a.Name = kv.Key.Replace("[R]", "").Replace("(R)", "").Replace("  ", " ").Trim();
                a.DownBps = kv.Value;
                double up;
                a.UpBps = tx.TryGetValue(kv.Key, out up) ? up : double.NaN;
                list.Add(a);
            }
            list.Sort(delegate(NetAdapter a, NetAdapter b)
            {
                double sa = a.DownBps + (double.IsNaN(a.UpBps) ? 0 : a.UpBps), sb = b.DownBps + (double.IsNaN(b.UpBps) ? 0 : b.UpBps);
                int c = sb.CompareTo(sa);
                return c != 0 ? c : string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            if (list.Count > MaxAdapters) list.RemoveRange(MaxAdapters, list.Count - MaxAdapters);
            return list;
        }

        internal const int MaxAdapters = 3;

        // Wi-Fi drivers add idle copies of the adapter ("Intel Wi-Fi 7 BE201 320MHz _2"): left out while they carry nothing.
        internal static bool IdleCopy(string name)
        {
            int u = (name ?? "").LastIndexOf(" _", StringComparison.Ordinal);
            if (u < 0 || u + 2 >= name.Length) return false;
            for (int i = u + 2; i < name.Length; i++) if (!char.IsDigit(name[i])) return false;
            return true;
        }

        // ------------------------------------------------ GPU: Task Manager method over GPU Engine counters
        void RefreshAdapters()
        {
            CloseAdapters();
            adaptersAt = NowMs();
            Kmt.ENUMADAPTERS2 e = new Kmt.ENUMADAPTERS2();
            if (Kmt.D3DKMTEnumAdapters2(ref e) != 0 || e.NumAdapters == 0) return;
            int itemSize = Marshal.SizeOf(typeof(Kmt.ADAPTERINFO));
            IntPtr arr = Marshal.AllocHGlobal(itemSize * (int)e.NumAdapters);
            IntPtr info = Marshal.AllocHGlobal(4096);
            try
            {
                e.pAdapters = arr;
                if (Kmt.D3DKMTEnumAdapters2(ref e) != 0) return;
                for (int i = 0; i < e.NumAdapters; i++)
                {
                    Kmt.ADAPTERINFO a = (Kmt.ADAPTERINFO)Marshal.PtrToStructure(new IntPtr(arr.ToInt64() + (long)i * itemSize), typeof(Kmt.ADAPTERINFO));
                    Adapter ad = new Adapter();
                    ad.Handle = a.hAdapter;
                    ad.Luid = string.Format(CultureInfo.InvariantCulture, "0x{0:X8}_0x{1:X8}", a.LuidHigh, a.LuidLow);
                    ad.Name = "GPU";
                    for (int b = 0; b < 4096; b += 4) Marshal.WriteInt32(info, b, 0);
                    if (Kmt.Query(a.hAdapter, Kmt.TYPE_REGISTRYINFO, info, 2080))
                    {
                        string n = Marshal.PtrToStringUni(info);
                        if (!string.IsNullOrEmpty(n)) ad.Name = n.Trim();
                    }
                    Marshal.WriteInt32(info, 0, 0);
                    if (Kmt.Query(a.hAdapter, Kmt.TYPE_ADAPTERTYPE, info, 4))
                    {
                        int bits = Marshal.ReadInt32(info);
                        ad.Software = (bits & 0x4) != 0;
                        ad.Integrated = (bits & 0x20) != 0;
                    }
                    string ln = ad.Name.ToLowerInvariant();
                    if (ln.Contains("microsoft basic") || ln.Contains("remote display")) ad.Software = true;
                    if (!ad.Integrated && ((ln.Contains("intel") && !ln.Contains("arc")) || ln == "amd radeon(tm) graphics")) ad.Integrated = true;
                    adapters.Add(ad);
                }
            }
            finally { Marshal.FreeHGlobal(arr); Marshal.FreeHGlobal(info); }
        }

        void CloseAdapters()
        {
            foreach (Adapter a in adapters)
            {
                Kmt.CLOSEADAPTER c = new Kmt.CLOSEADAPTER(); c.hAdapter = a.Handle;
                try { Kmt.D3DKMTCloseAdapter(ref c); } catch { }
            }
            adapters.Clear();
        }

        static string LuidOf(string instance)
        {
            int i = instance.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            if (i < 0) return null;
            int j = instance.IndexOf("_phys", i, StringComparison.OrdinalIgnoreCase);
            return j < 0 ? null : instance.Substring(i + 5, j - i - 5).ToUpperInvariant().Replace("0X", "0x");
        }

        // The adapter list is re-read every 5 minutes, and after 10 s when it came back empty or the counters name an
        // adapter it doesn't know (a driver update or reset gives the GPU a new LUID).
        internal static bool AdaptersStale(TimeSpan age, bool empty, bool unknownLuid)
        {
            if (age < TimeSpan.Zero || age.TotalMinutes > 5) return true;   // a negative age: the clock went back
            return (empty || unknownLuid) && age.TotalSeconds > 10;
        }

        // Due after periodMs, and at once when the clock went back.
        internal static bool Due(long nowMs, long lastMs, long periodMs) { return nowMs < lastMs || nowMs - lastMs >= periodMs; }

        internal static bool IsNvidia(string name)
        {
            string un = (name ?? "").ToUpperInvariant();
            return un.Contains("NVIDIA") || un.Contains("QUADRO") || un.Contains("GEFORCE") || un.Contains("TESLA") || un.Contains("RTX");
        }

        // NVML reads device 0, which stands for a given GPU only when it is the one NVIDIA GPU.
        internal static bool NvmlFits(IEnumerable<string> gpuNames)
        {
            int n = 0;
            foreach (string g in gpuNames) if (IsNvidia(g)) n++;
            return n == 1;
        }

        // A failed NVML open is tried again after 10 s, 20 s, 40 s ... up to every 10 minutes.
        internal static long NvmlRetryMs(int failures) { return Math.Min(600000L, 10000L << Math.Min(Math.Max(failures, 1) - 1, 6)); }

        bool KnownAdapter(string luid) { foreach (Adapter a in adapters) if (a.Luid == luid) return true; return false; }

        Dictionary<string, double> SampleGpu(HwSnapshot s)
        {
            // Sum each engine over all processes, then take the busiest engine per adapter (what Task Manager shows).
            Dictionary<string, double> engines = new Dictionary<string, double>();
            Dictionary<string, double> gpuRaw;
            bool gpuRead = Pdh.TryReadArray(cGpu, Pdh.FMT_DOUBLE | Pdh.FMT_NOCAP100, out gpuRaw);
            foreach (KeyValuePair<string, double> kv in gpuRaw)
            {
                string luid = LuidOf(kv.Key);
                int e = kv.Key.IndexOf("_eng_", StringComparison.OrdinalIgnoreCase);
                if (luid == null || e < 0) continue;
                int t = kv.Key.IndexOf("_engtype", e, StringComparison.OrdinalIgnoreCase);
                string key = luid + "|" + (t < 0 ? kv.Key.Substring(e) : kv.Key.Substring(e, t - e));
                double prev;
                engines[key] = engines.TryGetValue(key, out prev) ? prev + kv.Value : kv.Value;
            }
            Dictionary<string, double> perAdapter = new Dictionary<string, double>();
            foreach (KeyValuePair<string, double> kv in engines)
            {
                string luid = kv.Key.Substring(0, kv.Key.IndexOf('|'));
                double prev;
                if (!perAdapter.TryGetValue(luid, out prev) || kv.Value > prev) perAdapter[luid] = kv.Value;
            }
            // A LUID still unknown right after a re-read (a counter with no adapter behind it) is not asked about again
            // until the 5-minute re-read, so it can't trigger a re-read every 10 s.
            bool unknown = false;
            foreach (string l in perAdapter.Keys) if (!ghostLuids.Contains(l) && !KnownAdapter(l)) unknown = true;
            if (AdaptersStale(TimeSpan.FromMilliseconds(NowMs() - adaptersAt), adapters.Count == 0, unknown))
            {
                RefreshAdapters();
                ghostLuids.Clear();
                foreach (string l in perAdapter.Keys) if (!KnownAdapter(l)) ghostLuids.Add(l);
            }
            Dictionary<string, double> mem = new Dictionary<string, double>();
            foreach (KeyValuePair<string, double> kv in Pdh.ReadArray(cGpuMem, Pdh.FMT_DOUBLE))
            {
                string luid = LuidOf(kv.Key + "_phys");
                if (luid != null) { double prev; mem[luid] = (mem.TryGetValue(luid, out prev) ? prev : 0) + kv.Value; }
            }

            List<GpuInfo> list = new List<GpuInfo>();
            IntPtr perf = Marshal.AllocHGlobal(64);
            try
            {
                foreach (Adapter a in adapters)
                {
                    if (a.Software) continue;
                    bool dup = false;
                    foreach (GpuInfo g0 in list) if (g0.Luid == a.Luid) dup = true;
                    if (dup) continue;
                    GpuInfo g = new GpuInfo();
                    g.Name = a.Name; g.Luid = a.Luid; g.Integrated = a.Integrated;
                    double p;
                    if (perAdapter.TryGetValue(a.Luid, out p)) g.Percent = Math.Max(0, Math.Min(100, p));
                    else if (gpuRead) g.Percent = 0;   // read fine and this adapter is idle; a failed read stays unknown
                    double m;
                    if (mem.TryGetValue(a.Luid, out m)) g.MemUsedGB = m / (1024.0 * 1024 * 1024);
                    for (int b = 0; b < 64; b += 4) Marshal.WriteInt32(perf, b, 0);
                    if (Kmt.Query(a.Handle, Kmt.TYPE_PERFDATA, perf, 64))
                    {
                        int deci = Marshal.ReadInt32(perf, 56);       // D3DKMT_ADAPTER_PERFDATA.Temperature, deci-deg C
                        if (deci > 50 && deci < 1300) g.TempC = deci / 10.0;
                    }
                    list.Add(g);
                }
            }
            finally { Marshal.FreeHGlobal(perf); }

            // The NVML temperature (device 0) only with exactly 1 NVIDIA GPU; a failed open is tried again with back-off.
            List<string> names = new List<string>();
            foreach (GpuInfo g in list) names.Add(g.Name);
            if (NvmlFits(names))
                foreach (GpuInfo g in list)
                    if (double.IsNaN(g.TempC) && IsNvidia(g.Name))
                    {
                        if (nvml == null && NowMs() >= nvmlRetryAt)
                        {
                            nvml = Nvml.TryOpen();
                            if (nvml == null) nvmlRetryAt = NowMs() + NvmlRetryMs(++nvmlFails);
                        }
                        if (nvml != null) g.TempC = nvml.TempC();
                    }

            s.Gpus = list.ToArray();
            GpuInfo busiest = null;
            foreach (GpuInfo g in list)
            {
                if (double.IsNaN(g.Percent)) continue;
                if (busiest == null || g.Percent > busiest.Percent + 0.5 || (Math.Abs(g.Percent - busiest.Percent) <= 0.5 && busiest.Integrated && !g.Integrated)) busiest = g;
            }
            if (busiest != null) { s.GpuPercent = busiest.Percent; s.GpuName = busiest.Name; }
            foreach (GpuInfo g in list)
                if (!double.IsNaN(g.TempC) && (double.IsNaN(s.GpuTempC) || g.TempC > s.GpuTempC)) s.GpuTempC = g.TempC;
            return gpuRaw;
        }

        // ------------------------------------------------ CPU temperature: LibreHardwareMonitor, the opt-in helper, else ACPI zones
        // While the card is open it also lists every temperature readable without admin rights (s.Sensors): the hardware
        // monitor's sensors (CPU package and cores, GPU, drives, board) when it runs, the helper's CPU reading, every live
        // ACPI thermal zone and every GPU's temperature.
        void SampleCpuTemp(HwSnapshot s)
        {
            Dictionary<string, double> list = WantProcesses ? new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) : null;
            bool done = TryLhm(s);
            if (done && list != null) foreach (KeyValuePair<string, double> kv in lhmAll) list[kv.Key] = kv.Value;
            if (!done)
            {
                string hsrc, note;
                double ht = HelperFile.Read(out hsrc, out note);
                s.CpuTempHint = note;
                if (!double.IsNaN(ht)) { s.CpuTempC = ht; s.CpuTempSource = hsrc; done = true; if (list != null) list["CPU · " + hsrc] = ht; }
            }
            if (!done || list != null) SampleZones(s, done, list);
            if (list == null) return;
            foreach (GpuInfo g in s.Gpus)
                if (!double.IsNaN(g.TempC)) list["GPU · " + Painter.ShortGpu(g.Name)] = g.TempC;
            s.Sensors = TopList.Hottest(list, TopList.Count);
        }

        void SampleZones(HwSnapshot s, bool cpuKnown, Dictionary<string, double> list)
        {
            Dictionary<string, double> zones = new Dictionary<string, double>();
            foreach (KeyValuePair<string, double> kv in Pdh.ReadArray(cZone, Pdh.FMT_DOUBLE))
            {
                double c = kv.Value / 10.0 - 273.15;   // tenths of Kelvin
                zones[kv.Key] = c;
                double[] h;
                long now = NowMs() * TimeSpan.TicksPerMillisecond;
                if (!zoneHist.TryGetValue(kv.Key, out h)) { h = new double[] { c, c, now }; zoneHist[kv.Key] = h; }
                h[0] = Math.Min(h[0], c); h[1] = Math.Max(h[1], c);
                // A zone that has not moved by 0.1 deg in 3 minutes is a dead placeholder, not a CPU sensor.
                if (h[1] - h[0] < 0.1 && TimeSpan.FromTicks(now - (long)h[2]).TotalMinutes >= 3) deadZones.Add(kv.Key);
                else if (h[1] - h[0] >= 0.1) deadZones.Remove(kv.Key);
            }
            if (list != null)
                foreach (KeyValuePair<string, double> kv in zones)
                    if (ZonePicker.Plausible(kv.Value) && !deadZones.Contains(kv.Key)) list["ACPI zone " + ZonePicker.Short(kv.Key)] = Math.Round(kv.Value, 1);
            if (cpuKnown) return;
            string pick = ZonePicker.Pick(zones, deadZones);
            if (pick != null)
            {
                s.CpuTempC = Math.Round(zones[pick], 1);
                s.CpuTempSource = "ACPI thermal zone " + ZonePicker.Short(pick);
                s.CpuTempHint = "";
            }
        }

        bool TryLhm(HwSnapshot s)
        {
            long now = NowMs();
            if (lhm == null)
            {
                if (!Due(now, lhmCheckAt, 60000)) return false;
                lhmCheckAt = now;
                lhm = LhmReader.Open();
                if (lhm == null) { lhmCheckAt = NowMs(); return false; }
            }
            if (Due(now, lhmReadAt, 3000))
            {
                lhmReadAt = now;
                string name;
                Dictionary<string, double> all = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                double t = LhmReader.Read(lhm, out name, all);
                lhmAll = all;
                if (double.IsNaN(t)) { lhm = null; lhmCheckAt = NowMs(); lhmTemp = double.NaN; return false; }
                lhmTemp = t; lhmName = name;
            }
            if (double.IsNaN(lhmTemp)) return false;
            s.CpuTempC = Math.Round(lhmTemp, 1);
            s.CpuTempSource = lhmName;
            return true;
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { if (query != IntPtr.Zero) Pdh.PdhCloseQuery(query); } catch { }
            query = IntPtr.Zero;
            if (procs != null) procs.Dispose();
            CloseAdapters();
        }
    }

    // 5-second limit on WMI connections and queries so a hung WMI service or provider cannot stall a sampler thread.
    internal static class WmiLimits
    {
        public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);

        public static System.Management.ManagementScope Scope(string ns)
        {
            System.Management.ConnectionOptions opt = new System.Management.ConnectionOptions();
            opt.Timeout = Timeout;
            return new System.Management.ManagementScope(ns, opt);
        }

        public static System.Management.ManagementObjectSearcher Searcher(System.Management.ManagementScope scope, string wql)
        {
            System.Management.EnumerationOptions opt = new System.Management.EnumerationOptions();
            opt.Timeout = Timeout;
            return new System.Management.ManagementObjectSearcher(scope, new System.Management.ObjectQuery(wql), opt);
        }
    }

    // LibreHardwareMonitor / OpenHardwareMonitor publish sensors over WMI while they run (best CPU source on desktops).
    internal static class LhmReader
    {
        static readonly string[] Namespaces = { @"root\LibreHardwareMonitor", @"root\OpenHardwareMonitor" };
        static readonly string[] Preferred = { "CPU Package", "Core (Tctl/Tdie)", "Core (Tdie)", "Core (Tctl)", "Core Max", "Core Average", "CPU Cores" };
        const string SensorQuery = "SELECT Name,Value,Parent FROM Sensor WHERE SensorType='Temperature'";

        internal static System.Management.ManagementScope NewScope(string ns) { return WmiLimits.Scope(ns); }
        internal static System.Management.ManagementObjectSearcher NewSearcher(System.Management.ManagementScope sc) { return WmiLimits.Searcher(sc, SensorQuery); }

        public static object Open()
        {
            foreach (string ns in Namespaces)
            {
                try
                {
                    System.Management.ManagementScope sc = NewScope(ns);
                    sc.Connect();
                    string dummy;
                    if (!double.IsNaN(Read(sc, out dummy, null))) return sc;
                }
                catch { }
            }
            return null;
        }

        // all (may be null): every temperature sensor, named by its kind ("CPU · CPU Package", "Drive · Temperature").
        public static double Read(object scope, out string name, Dictionary<string, double> all)
        {
            name = "";
            try
            {
                System.Management.ManagementScope sc = (System.Management.ManagementScope)scope;
                Dictionary<string, double> found = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                using (System.Management.ManagementObjectSearcher srch = NewSearcher(sc))
                using (System.Management.ManagementObjectCollection res = srch.Get())
                {
                    foreach (System.Management.ManagementObject o in res)
                    {
                        string parent = Convert.ToString(o["Parent"]) ?? "";
                        double v = Convert.ToDouble(o["Value"], CultureInfo.InvariantCulture);
                        string sensor = Convert.ToString(o["Name"]) ?? "";
                        if (v <= 5 || v >= 125) continue;
                        if (all != null && SensorNames.Listed(sensor)) all[SensorNames.Label(parent, sensor)] = Math.Round(v, 1);
                        if (parent.IndexOf("cpu", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        found[sensor] = v;
                    }
                }
                foreach (string p in Preferred)
                {
                    double v;
                    if (found.TryGetValue(p, out v)) { name = "Hardware monitor: " + p; return v; }
                }
                double max = double.NaN;
                foreach (KeyValuePair<string, double> kv in found) if (double.IsNaN(max) || kv.Value > max) { max = kv.Value; name = "Hardware monitor: " + kv.Key; }
                return max;
            }
            catch { return double.NaN; }
        }
    }

    // Names for the card's hottest-sensors list (pure, unit-tested).
    public static class SensorNames
    {
        // Derived values (distance to TjMax, averages, maxima) repeat a real sensor and stay out.
        public static bool Listed(string sensor)
        {
            string n = (sensor ?? "").ToLowerInvariant();
            return n.Length > 0 && !n.Contains("distance") && !n.Contains("tjmax") && !n.Contains("average") && !n.Contains("max");
        }

        // The hardware monitor's parent id says the kind: /intelcpu/0, /gpu-nvidia/0, /nvme/0, /hdd/0, /lpc/..., /ram.
        public static string Label(string parent, string sensor)
        {
            string p = (parent ?? "").ToLowerInvariant();
            string kind = p.Contains("cpu") ? "CPU" : p.Contains("gpu") ? "GPU" : p.Contains("nvme") || p.Contains("hdd") || p.Contains("ssd") || p.Contains("storage") ? "Drive" :
                          p.Contains("ram") || p.Contains("memory") || p.Contains("dimm") ? "Memory" : "Board";
            string n = (sensor ?? "").Trim();
            return n.StartsWith(kind, StringComparison.OrdinalIgnoreCase) ? n : kind + " · " + n;
        }
    }
}
