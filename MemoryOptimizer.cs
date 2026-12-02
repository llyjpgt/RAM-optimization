using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Principal;

namespace RamOptimization
{
    internal sealed class MemorySnapshot
    {
        public ulong TotalPhysicalBytes { get; set; }
        public ulong AvailablePhysicalBytes { get; set; }
        public ulong UsedPhysicalBytes
        {
            get
            {
                return TotalPhysicalBytes >= AvailablePhysicalBytes
                    ? TotalPhysicalBytes - AvailablePhysicalBytes
                    : 0UL;
            }
        }
        public uint MemoryLoadPercent { get; set; }
    }

    internal sealed class OptimizationResult
    {
        public long WorkingSetCleanedBytes { get; set; }
        public long PhysicalFreedBytes { get; set; }
        public MemorySnapshot BeforeSnapshot { get; set; }
        public MemorySnapshot AfterSnapshot { get; set; }
        public int CleanedProcessCount { get; set; }
        public int SkippedProcessCount { get; set; }
        public long DurationMs { get; set; }
    }

    internal static class MemoryOptimizer
    {
        public static MemorySnapshot GetSnapshot()
        {
            NativeMethods.MEMORYSTATUSEX mem = new NativeMethods.MEMORYSTATUSEX();
            mem.dwLength = (uint)Marshal.SizeOf(typeof(NativeMethods.MEMORYSTATUSEX));
            if (!NativeMethods.GlobalMemoryStatusEx(ref mem))
            {
                return new MemorySnapshot();
            }

            MemorySnapshot snapshot = new MemorySnapshot();
            snapshot.TotalPhysicalBytes = mem.ullTotalPhys;
            snapshot.AvailablePhysicalBytes = mem.ullAvailPhys;
            snapshot.MemoryLoadPercent = mem.dwMemoryLoad;
            return snapshot;
        }

        public static bool IsRunningAsAdministrator()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        public static OptimizationResult Optimize(Action<string> progressCallback)
        {
            Stopwatch sw = Stopwatch.StartNew();

            if (progressCallback != null)
            {
                progressCallback("正在检查内存使用情况...");
            }

            MemorySnapshot before = GetSnapshot();
            NativeMethods.TryEnableDebugPrivilege();

            if (progressCallback != null)
            {
                progressCallback("正在清理未用内存...");
            }

            long workingSetCleaned = 0;
            int cleanedCount = 0;
            int skippedCount = 0;

            Process[] processes = Process.GetProcesses();
            for (int i = 0; i < processes.Length; i++)
            {
                Process p = processes[i];
                try
                {
                    if (p.Id == 0 || p.Id == 4)
                    {
                        skippedCount++;
                        continue;
                    }

                    IntPtr hProc = IntPtr.Zero;
                    try
                    {
                        hProc = NativeMethods.OpenProcess(
                            NativeMethods.PROCESS_QUERY_INFORMATION | NativeMethods.PROCESS_SET_QUOTA,
                            false,
                            p.Id);
                        if (hProc == IntPtr.Zero)
                        {
                            hProc = NativeMethods.OpenProcess(
                                NativeMethods.PROCESS_QUERY_LIMITED_INFORMATION | NativeMethods.PROCESS_SET_QUOTA,
                                false,
                                p.Id);
                        }

                        if (hProc == IntPtr.Zero)
                        {
                            skippedCount++;
                            continue;
                        }

                        long beforeWs = NativeMethods.GetWorkingSetBytes(hProc);
                        if (NativeMethods.EmptyWorkingSet(hProc))
                        {
                            long afterWs = NativeMethods.GetWorkingSetBytes(hProc);
                            if (beforeWs > 0 && afterWs >= 0 && beforeWs > afterWs)
                            {
                                workingSetCleaned += (beforeWs - afterWs);
                            }

                            cleanedCount++;
                        }
                        else
                        {
                            skippedCount++;
                        }
                    }
                    finally
                    {
                        if (hProc != IntPtr.Zero)
                        {
                            NativeMethods.CloseHandle(hProc);
                        }
                    }
                }
                catch
                {
                    skippedCount++;
                }
                finally
                {
                    p.Dispose();
                }
            }

            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                NativeMethods.EmptyWorkingSet(NativeMethods.GetCurrentProcess());
            }
            catch
            {
            }

            MemorySnapshot after = GetSnapshot();
            sw.Stop();

            long physicalFreed = 0;
            if (before.UsedPhysicalBytes > after.UsedPhysicalBytes)
            {
                physicalFreed = (long)(before.UsedPhysicalBytes - after.UsedPhysicalBytes);
            }

            OptimizationResult result = new OptimizationResult();
            result.WorkingSetCleanedBytes = workingSetCleaned;
            result.PhysicalFreedBytes = physicalFreed;
            result.BeforeSnapshot = before;
            result.AfterSnapshot = after;
            result.CleanedProcessCount = cleanedCount;
            result.SkippedProcessCount = skippedCount;
            result.DurationMs = sw.ElapsedMilliseconds;
            return result;
        }

        public static string FormatSize(ulong bytes)
        {
            const double KB = 1024.0;
            const double MB = KB * 1024.0;
            const double GB = MB * 1024.0;

            if (bytes >= (ulong)GB)
            {
                return string.Format("{0:F2} GB", bytes / GB);
            }
            if (bytes >= (ulong)MB)
            {
                double mbVal = bytes / MB;
                return mbVal >= 100.0
                    ? string.Format("{0:F0} MB", mbVal)
                    : string.Format("{0:F1} MB", mbVal);
            }
            if (bytes >= (ulong)KB)
            {
                return string.Format("{0:F0} KB", bytes / KB);
            }
            return string.Format("{0} B", bytes);
        }

        public static string FormatSize(long bytes)
        {
            if (bytes <= 0)
            {
                return "0 MB";
            }
            return FormatSize((ulong)bytes);
        }
    }
}
