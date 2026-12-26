using System;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Threading;
using LibreHardwareMonitor.Hardware;
if (args.Length != 1 || !int.TryParse(args[0], out var id)) return;
try
{
    using var owner = Process.GetProcessById(id);
    if (owner.ProcessName != "WattDesk") return;
    using var map = MemoryMappedFile.CreateNew(@"Local\WattDeskTemp" + id, 32);
    using var view = map.CreateViewAccessor();
    var pc = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
    try
    {
        pc.Open();
        while (!owner.HasExited)
        {
            float temp = -1, power = -1, gpu = -1, gt = -1;
            foreach (var hw in pc.Hardware) try
                {
                    hw.Update();
                    foreach (var s in hw.Sensors)
                    {
                        if (s.Value is not float v || v <= 0 || !float.IsFinite(v)) continue;
                        if (hw.HardwareType == HardwareType.Cpu)
                        {
                            if (s.SensorType == SensorType.Temperature && s.Name is "CPU Package" or "Core (Tctl/Tdie)" or "CPU (Tctl/Tdie)" or "CPU (Tdie)") temp = v;
                            if (s.SensorType == SensorType.Power && s.Name == "CPU Package") power = v;
                        }
                        if (hw.HardwareType.ToString().StartsWith("Gpu"))
                        {
                            if (s.SensorType == SensorType.Power && s.Name is "GPU Package" or "GPU Power" or "GPU Board Power" or "GPU Total Board Power") gpu = Math.Max(gpu, v);
                            if (s.SensorType == SensorType.Temperature && s.Name == "GPU Core") gt = v;
                        }
                    }
                }
                catch { }
            view.Write(0, temp); view.Write(16, power); view.Write(20, gpu); view.Write(24, gt); view.Write(8, DateTime.UtcNow.Ticks);
            for (int i = 0; i < 4 && !owner.WaitForExit(2000); i++)
                if (!Idle.Check()) break;
        }
    }
    finally { pc.Close(); }
}
catch { }

static class Idle
{
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool GetLastInputInfo(ref Info info);
    struct Info { public uint size, time; }
    public static bool Check()
    {
        var info = new Info { size=8 };
        return GetLastInputInfo(ref info) && unchecked((uint)Environment.TickCount-info.time)>=300000;
    }
}
