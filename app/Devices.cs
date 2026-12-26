using System;
using System.Text;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

partial class MeterEngine
{
    [DllImport("user32.dll")]
    static extern int GetDisplayConfigBufferSizes(uint flags, out uint paths, out uint modes);
    [DllImport("user32.dll")]
    static extern int QueryDisplayConfig(uint flags, ref uint paths, IntPtr pathBuffer, ref uint modes, IntPtr modeBuffer, IntPtr topology);
    int displayCount;
    long nextDisplayCheck;
    int Screens()
    {
        if (off) { displayCount = 0; nextDisplayCheck = 0; return 0; }
        if (Environment.TickCount64 >= nextDisplayCheck)
        {
            displayCount = ActivePaths();
            nextDisplayCheck = Environment.TickCount64 + 5000;
        }
        return ScreenPower(displayCount, extra.ScreenWatts);
    }
    static int ScreenPower(int count, int watts) => Math.Max(0, count) * Math.Clamp(watts, 0, 1500);
    static int ActivePaths()
    {
        // QDC_ONLY_ACTIVE_PATHS returns one path per target, including cloned displays.
        for (int attempt = 0; attempt < 3; attempt++)
        {
            if (GetDisplayConfigBufferSizes(2, out uint n, out uint m) != 0 || n > 4096 || m > 8192) break;
            if (n == 0) return 0;
            // Reserve more than the current DISPLAYCONFIG_PATH_INFO / MODE_INFO sizes.
            IntPtr paths = Marshal.AllocHGlobal((int)n * 128), modes = Marshal.AllocHGlobal((int)m * 128);
            try
            {
                int result = QueryDisplayConfig(2, ref n, paths, ref m, modes, IntPtr.Zero);
                if (result == 0) return (int)n;
                if (result != 122) break;
            }
            finally { Marshal.FreeHGlobal(paths); Marshal.FreeHGlobal(modes); }
        }
        return Screen.AllScreens.Length;
    }

    [ComImport, Guid("78ee5945-c36e-4b13-a669-005dd11c0f06"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Factory
    {
        void CreateAdapterList(uint count, ref Guid filter, ref Guid iid, out AdapterList list);
    }
    [ComImport, Guid("526c7776-40e9-459b-b711-f32ad76dfc28"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface AdapterList
    {
        void GetAdapter(uint index, ref Guid iid, out Adapter adapter);
        [PreserveSig] uint GetAdapterCount();
    }
    [ComImport, Guid("f0db4c7f-fe5a-42a2-bd62-f2a6cf6fc83e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface Adapter
    {
        [PreserveSig] byte IsValid();
        [PreserveSig] byte IsAttributeSupported(ref Guid attribute);
        [PreserveSig] byte IsPropertySupported(uint property);
        void GetProperty(uint property, nuint size, IntPtr bytes);
        void GetPropertySize(uint property, out nuint size);
    }
    [DllImport("dxcore.dll")]
    static extern int DXCoreCreateAdapterFactory(ref Guid iid, out Factory factory);
    record Device(string Name, bool Integrated);
    record Reading(string Name, double Watts, double Temperature);
    record CardPower(string Name, bool Integrated, double Watts, double Temperature, bool Estimate);
    static byte[] Property(Adapter adapter, uint property)
    {
        adapter.GetPropertySize(property, out nuint size);
        if (size < 1 || size > 8192) throw new InvalidOperationException();
        byte[] value = new byte[size];
        var pin = GCHandle.Alloc(value, GCHandleType.Pinned); try { adapter.GetProperty(property, size, pin.AddrOfPinnedObject()); } finally { pin.Free(); }
        return value;
    }
    static List<Device> Inventory()
    {
        var result = new List<Device>();
        try
        {
            Guid fid = typeof(Factory).GUID, lid = typeof(AdapterList).GUID, aid = typeof(Adapter).GUID;
            Guid filter = new("8c47866b-7583-450d-f0f0-6bada895af4b");
            Marshal.ThrowExceptionForHR(DXCoreCreateAdapterFactory(ref fid, out var f));
            try
            {
                f.CreateAdapterList(1, ref filter, ref lid, out var list);
                try
                {
                    for (uint i = 0; i < list.GetAdapterCount(); i++)
                    {
                        list.GetAdapter(i, ref aid, out var a);
                        try
                        {
                            if (Property(a, 11)[0] == 0) continue;
                            var name = Encoding.UTF8.GetString(Property(a, 2)).TrimEnd('\0').Trim();
                            bool integrated = a.IsPropertySupported(12) != 0 ? Property(a, 12)[0] != 0 : LikelyIntegrated(name);
                            result.Add(new Device(name, integrated));
                        }
                        finally { Marshal.ReleaseComObject(a); }
                    }
                }
                finally { Marshal.ReleaseComObject(list); }
            }
            finally { Marshal.ReleaseComObject(f); }
        }
        catch { result.Clear(); }
        if (result.Count == 0)
            foreach (var n in Query("Win32_VideoController", "Name"))
                if (!n.Contains("Remote Display") && !n.Contains("Virtual Display")) result.Add(new Device(n, LikelyIntegrated(n)));
        return result;
    }
    static bool LikelyIntegrated(string name)
    {
        var n = name.ToLowerInvariant();
        return n.Contains("intel") && !n.Contains("arc") || n.Contains("radeon") && !n.Contains(" rx ") && !n.Contains(" pro ") && (n.Contains("graphics") || n.EndsWith("m"));
    }
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint count);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetName(IntPtr d, StringBuilder name, uint length);
    static List<Reading> Nvidia()
    {
        var list = new List<Reading>();
        try
        {
            if (!init) init = nvmlInit_v2() == 0;
            if (!init || nvmlDeviceGetCount_v2(out uint count) != 0) return list;
            for (uint i = 0; i < count; i++)
            {
                if (nvmlDeviceGetHandleByIndex_v2(i, out var d) != 0) continue;
                var name = new StringBuilder(128);
                if (nvmlDeviceGetName(d, name, 128) != 0) continue;
                double watts = nvmlDeviceGetPowerUsage(d, out uint mw) == 0 && mw < 3000000 ? mw / 1000d : -1;
                double temp = nvmlDeviceGetTemperature(d, 0, out uint t) == 0 && t < 140 ? t : -1;
                list.Add(new Reading(name.ToString(), watts, temp));
            }
        }
        catch { }
        return list;
    }
    static string Key(string s) => new string(s.ToLowerInvariant().Replace("(r)", "").Replace("(tm)", "").Where(char.IsLetterOrDigit).ToArray());
    static string Vendor(string name)
    {
        var s = Key(name);
        if (s.Contains("nvidia") || s.Contains("geforce")) return "nv";
        if (s.Contains("amd") || s.Contains("radeon")) return "amd";
        return s.Contains("intel") ? "intel" : "";
    }
    static Reading[] Match(List<Device> inventory, List<Reading> source)
    {
        var pool = new List<Reading>(source);
        var slots = new Reading[inventory.Count];
        for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < slots.Length; i++)
            {
                if (slots[i] != null) continue;
                var name = inventory[i].Name;
                var vendor = Vendor(name);
                int j = pool.FindIndex(x => pass == 0 ? Key(x.Name) == Key(name) :
                    vendor != "" && Vendor(x.Name) == vendor &&
                    inventory.Where((a, k) => slots[k] == null && Vendor(a.Name) == vendor).Count() == 1 && pool.Count(a => Vendor(a.Name) == vendor) == 1);
                if (j >= 0) { slots[i] = pool[j]; pool.RemoveAt(j); }
            }
        return slots;
    }
    static CardPower[] Resolve(List<Device> devices, List<Reading> nv, List<Reading> helper, double fallback)
    {
        var inventory = new List<Device>(devices);
        if (inventory.Count == 0) foreach (var h in helper) inventory.Add(new Device(h.Name, LikelyIntegrated(h.Name)));
        var known = inventory.Where(x => Vendor(x.Name) == "nv").ToList();
        var missing = new List<Reading>(nv);
        foreach (var device in known.ToArray())
        {
            int match = missing.FindIndex(r => Key(r.Name) == Key(device.Name));
            if (match < 0) continue;
            known.Remove(device); missing.RemoveAt(match);
        }
        foreach (var x in missing.Skip(known.Count)) inventory.Add(new Device(x.Name, false));
        var primary = Match(inventory, nv); var secondary = Match(inventory, helper);
        return inventory.Select((d, i) =>
        {
            double w = primary[i]?.Watts ?? -1, t = primary[i]?.Temperature ?? -1;
            if (w < 0) w = secondary[i]?.Watts ?? -1;
            if (t < 0) t = secondary[i]?.Temperature ?? -1;
            bool estimate = !d.Integrated && (!double.IsFinite(w) || w < 0);
            return new CardPower(d.Name, d.Integrated, d.Integrated ? 0 : estimate ? fallback : w, t, estimate);
        }).ToArray();
    }
    List<Device> inventory = new();
    List<Reading> helperCards = new();
    CardPower[] graphics = Array.Empty<CardPower>();
    string CardId(int index)
    {
        var name = graphics[index].Name;
        int slot = graphics.Take(index).Count(x => x.Name == name);
        return name + "#" + slot;
    }
    long refreshDevices;
    CardPower[] ReadGraphics()
    {
        if (Environment.TickCount64 >= refreshDevices)
        {
            inventory = Inventory();
            refreshDevices = Environment.TickCount64 + 60000;
        }
        return Resolve(inventory, Nvidia(), helperCards, extra.GpuFallback);
    }
}
