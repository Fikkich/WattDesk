using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Management;

partial class MeterEngine
{
    // Windows reports process CPU as a percentage of one logical processor.
    static double WorkScore(string name, double cpu, double gpu, int cores)
    {
        if (name.ToLowerInvariant() is "dwm" or "csrss" or "system" or "idle" or "lockapp"
            or "wattdesk" or "wattdesk.cpusensor" or "wmiprvse" or "sihost") return 0;
        double cpuShare = cpu / Math.Max(1, cores);
        return gpu >= 15 || cpuShare >= 12 || cpu >= 90 ? Math.Max(gpu, cpuShare) : 0;
    }

    int workerPid;
    long workerUntil;
    bool Working => workerPid > 0 && Environment.TickCount64 < workerUntil;

    void UpdateActivity(bool noInput, int worker, int interval, long now)
    {
        if (!noInput || now >= workerUntil) workerPid = 0;
        if (noInput && worker > 0)
        {
            workerPid = worker;
            workerUntil = now + Math.Max(10000, interval * 2000);
        }
    }

    static int BusyProcess()
    {
        var loads = new Dictionary<int, (double cpu, double gpu)>();
        try
        {
            using var query = new ManagementObjectSearcher("SELECT Name, UtilizationPercentage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine WHERE UtilizationPercentage > 0");
            using var rows = query.Get();
            foreach (ManagementObject row in rows)
            {
                string name = row["Name"] as string;
                if (name == null || !name.StartsWith("pid_")) continue;
                int end = name.IndexOf('_', 4);
                if (end <= 4 || !int.TryParse(name.AsSpan(4, end-4), out int pid)) continue;
                loads[pid] = (0, Math.Max(loads.GetValueOrDefault(pid).gpu, Convert.ToDouble(row["UtilizationPercentage"])));
            }
        }
        catch (ManagementException) { }
        catch (UnauthorizedAccessException) { }
        try
        {
            using var query = new ManagementObjectSearcher("SELECT IDProcess, PercentProcessorTime FROM Win32_PerfFormattedData_PerfProc_Process WHERE PercentProcessorTime >= 10");
            using var rows = query.Get();
            foreach (ManagementObject row in rows)
            {
                int pid = Convert.ToInt32(row["IDProcess"]);
                loads[pid] = (Convert.ToDouble(row["PercentProcessorTime"]), loads.GetValueOrDefault(pid).gpu);
            }
        }
        catch (ManagementException) { }
        catch (UnauthorizedAccessException) { }
        using var current = Process.GetCurrentProcess();
        int sessionId = current.SessionId;
        int winner = 0;
        double best = 0;
        foreach (var (pid, load) in loads)
        {
            if (pid <= 4 || pid == Environment.ProcessId || load.gpu < 15 && load.cpu < 10) continue;
            try
            {
                using var process = Process.GetProcessById(pid);
                if (process.SessionId != sessionId) continue;
                double score = WorkScore(process.ProcessName, load.cpu, load.gpu, Environment.ProcessorCount);
                if (score > best) { winner = pid; best = score; }
            }
            catch (Exception) { } // Process exited or is protected.
        }
        return winner;
    }
}
