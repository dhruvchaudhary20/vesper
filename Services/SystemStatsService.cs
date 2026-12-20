using System;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Vesper.Models;

namespace Vesper.Services
{
    public sealed class SystemStatsService : IDisposable
    {
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private class MEMORYSTATUSEX
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
            public MEMORYSTATUSEX()
            {
                dwLength = (uint)Marshal.SizeOf(typeof(MEMORYSTATUSEX));
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct FILETIME
        {
            public uint dwLowDateTime;
            public uint dwHighDateTime;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Auto, SetLastError = true)]
        private static extern bool GlobalMemoryStatusEx([In, Out] MEMORYSTATUSEX lpBuffer);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetSystemTimes(out FILETIME idleTime, out FILETIME kernelTime, out FILETIME userTime);

        private readonly object _lock = new object();
        private readonly float[] _cpuHistory = new float[40];
        private ulong _prevIdle;
        private ulong _prevKernel;
        private ulong _prevUser;
        private long _prevRx;
        private long _prevTx;
        private DateTime _prevSampleUtc = DateTime.UtcNow;
        private System.Threading.Timer _timer;
        private SystemStatsSnapshot _current = new SystemStatsSnapshot();
        private bool _initialized;

        public event Action<SystemStatsSnapshot> StatsUpdated;

        public SystemStatsSnapshot Current
        {
            get { lock (_lock) { return _current; } }
        }

        public void Start()
        {
            Sample();
            _timer = new System.Threading.Timer(delegate { Sample(); }, null, 1200, 1200);
        }

        private static ulong ToUInt64(FILETIME ft)
        {
            return ((ulong)ft.dwHighDateTime << 32) | ft.dwLowDateTime;
        }

        private void Sample()
        {
            try
            {
                float cpu = 0f;
                FILETIME idleFt, kernFt, userFt;
                if (GetSystemTimes(out idleFt, out kernFt, out userFt))
                {
                    ulong idle = ToUInt64(idleFt);
                    ulong kern = ToUInt64(kernFt);
                    ulong user = ToUInt64(userFt);
                    if (_initialized)
                    {
                        ulong di = idle - _prevIdle;
                        ulong dk = kern - _prevKernel;
                        ulong du = user - _prevUser;
                        ulong total = dk + du;
                        if (total > 0)
                            cpu = (float)Math.Max(0.0, Math.Min(100.0, (total - di) * 100.0 / total));
                    }
                    _prevIdle = idle;
                    _prevKernel = kern;
                    _prevUser = user;
                }

                float ramPct = 0f;
                double ramUsed = 0, ramTotal = 0;
                MEMORYSTATUSEX mem = new MEMORYSTATUSEX();
                if (GlobalMemoryStatusEx(mem) && mem.ullTotalPhys > 0)
                {
                    ramTotal = mem.ullTotalPhys / (1024.0 * 1024.0 * 1024.0);
                    double avail = mem.ullAvailPhys / (1024.0 * 1024.0 * 1024.0);
                    ramUsed = Math.Max(0, ramTotal - avail);
                    ramPct = (float)(ramUsed / ramTotal * 100.0);
                }

                float diskPct = 0f;
                double diskFree = 0;
                try
                {
                    string sysDrive = Path.GetPathRoot(Environment.SystemDirectory);
                    DriveInfo di = new DriveInfo(sysDrive);
                    if (di.IsReady && di.TotalSize > 0)
                    {
                        diskFree = di.AvailableFreeSpace / (1024.0 * 1024.0 * 1024.0);
                        diskPct = (float)((di.TotalSize - di.AvailableFreeSpace) * 100.0 / di.TotalSize);
                    }
                }
                catch { }

                long rx = 0, tx = 0;
                try
                {
                    NetworkInterface[] nics = NetworkInterface.GetAllNetworkInterfaces();
                    for (int i = 0; i < nics.Length; i++)
                    {
                        if (nics[i].OperationalStatus != OperationalStatus.Up) continue;
                        if (nics[i].NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                        IPv4InterfaceStatistics st = nics[i].GetIPv4Statistics();
                        rx += st.BytesReceived;
                        tx += st.BytesSent;
                    }
                }
                catch { }

                DateTime nowUtc = DateTime.UtcNow;
                double dt = (nowUtc - _prevSampleUtc).TotalSeconds;
                double downKbps = 0, upKbps = 0;
                if (_initialized && dt > 0.2)
                {
                    downKbps = Math.Max(0, (rx - _prevRx) / 1024.0 / dt);
                    upKbps = Math.Max(0, (tx - _prevTx) / 1024.0 / dt);
                }
                _prevRx = rx;
                _prevTx = tx;
                _prevSampleUtc = nowUtc;
                _initialized = true;

                bool hasBattery = false;
                int batPct = 0;
                bool charging = false;
                try
                {
                    PowerStatus ps = SystemInformation.PowerStatus;
                    if ((ps.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0 && ps.BatteryLifePercent <= 1.0f)
                    {
                        hasBattery = true;
                        batPct = (int)Math.Round(ps.BatteryLifePercent * 100.0);
                        charging = (ps.PowerLineStatus == PowerLineStatus.Online);
                    }
                }
                catch { }

                float[] histCopy = new float[_cpuHistory.Length];
                lock (_lock)
                {
                    Array.Copy(_cpuHistory, 1, _cpuHistory, 0, _cpuHistory.Length - 1);
                    _cpuHistory[_cpuHistory.Length - 1] = cpu;
                    Array.Copy(_cpuHistory, histCopy, _cpuHistory.Length);
                }

                SystemStatsSnapshot snap = new SystemStatsSnapshot
                {
                    CpuPercent = cpu,
                    RamPercent = ramPct,
                    RamUsedGb = ramUsed,
                    RamTotalGb = ramTotal,
                    DiskPercent = diskPct,
                    DiskFreeGb = diskFree,
                    NetDownKbps = downKbps,
                    NetUpKbps = upKbps,
                    HasBattery = hasBattery,
                    BatteryPercent = batPct,
                    IsCharging = charging,
                    Uptime = TimeSpan.FromMilliseconds(Environment.TickCount & int.MaxValue),
                    CpuHistory = histCopy
                };

                lock (_lock) { _current = snap; }
                Action<SystemStatsSnapshot> h = StatsUpdated;
                if (h != null) h(snap);
            }
            catch { }
        }

        public void Dispose()
        {
            if (_timer != null) _timer.Dispose();
        }
    }
}
