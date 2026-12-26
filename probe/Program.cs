using System;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Threading;
using System.Collections.Generic;
using System.Text.Json;
using LibreHardwareMonitor.Hardware;
if (args.Length != 1 || !int.TryParse(args[0], out var id)) return;
try
{
    using var owner = Process.GetProcessById(id);
    if (owner.ProcessName != "WattDesk") return;
    using var map = MemoryMappedFile.CreateNew(@"Local\WattDeskTemp" + id, 65536);
    using var view = map.CreateViewAccessor();
    var pc = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
    try
    {
        pc.Open();
        while (!owner.HasExited)
        {
            float temp = -1, power = -1;
            var cards = new List<object>();
            foreach (var hw in pc.Hardware) try
                {
                    hw.Update();
                    float gpu = -1, gt = -1; int priority = 0;
                    foreach (var s in hw.Sensors)
                    {
                        if (s.Value is not float v || v < 0 || !float.IsFinite(v)) continue;
                        if (hw.HardwareType == HardwareType.Cpu)
                        {
                            if (s.SensorType == SensorType.Temperature && s.Name is "CPU Package" or "Core (Tctl/Tdie)" or "CPU (Tctl/Tdie)" or "CPU (Tdie)") temp = v;
                            if (s.SensorType == SensorType.Power && s.Name == "CPU Package") power = v;
                        }
                        if (hw.HardwareType.ToString().StartsWith("Gpu"))
                        {
                            if (s.SensorType == SensorType.Power)
                            {
                                int rank = s.Name switch { "GPU Total Board Power" => 5, "GPU Board Power" => 4, "GPU Package" => 3, "GPU Power" => 2, "GPU PPT" => 1, _ => 0 };
                                if (rank > priority && v < 3000) { priority = rank; gpu = v; }
                            }
                            if (s.SensorType == SensorType.Temperature && s.Name == "GPU Core") gt = v;
                        }
                    }
                    if (hw.HardwareType.ToString().StartsWith("Gpu"))
                        cards.Add(new { Name = hw.Name, Watts = gpu, Temperature = gt });
                }
                catch { }
            var bytes = JsonSerializer.SerializeToUtf8Bytes(cards);
            view.Write(8, 0L);
            view.Write(0, temp); view.Write(16, power);
            if (bytes.Length <= 65504) { view.WriteArray(32, bytes, 0, bytes.Length); view.Write(20, bytes.Length); }
            view.Write(8, DateTime.UtcNow.Ticks);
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
        var info = new Info { size = 8 };
        return GetLastInputInfo(ref info) && unchecked((uint)Environment.TickCount - info.time) >= 300000;
    }
}
