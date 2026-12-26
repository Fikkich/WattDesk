using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Management;
using System.Runtime.InteropServices;
using System.Drawing;
using System.Windows.Forms;
using System.Text.Json;
partial class MeterEngine
{
    public class Extra
    {
        public Dictionary<string, string> Paths { get; set; } = new(); public int Interval { get; set; } = 3;
        public Dictionary<string, double[]> Data { get; set; } = new();
        public bool DirectTariff { get; set; }
        public Dictionary<string, Dictionary<string,double>> Expenses { get; set; } = new();
        public Dictionary<string, double> CardKwh { get; set; } = new();
        public double CpuFallback { get; set; } = 35;
        public double GpuFallback { get; set; } = 20;
        public int ScreenWatts { get; set; } = 25;
        public int Theme { get; set; }
        public bool Widget { get; set; }
        public bool Digits { get; set; } = true;
        public int X { get; set; } = 40;
        public int Y { get; set; } = 80;
        public int Alpha { get; set; } = 85;
    }
    Extra extra = new();
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out int id);
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Input info);
    struct Input { public uint size, time; }
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device, int type, out uint degrees);
    static bool NoInput()
    {
        var i = new Input { size = 8 };
        return GetLastInputInfo(ref i) && unchecked((uint)Environment.TickCount - i.time) >= 300000;
    }
    string Active()
    {
        if (NoInput())
        {
            if (Working)
            {
                try
                {
                    using var worker = Process.GetProcessById(workerPid);
                    string appName = worker.ProcessName;
                    Remember(worker, appName);
                    return appName;
                }
                catch { workerPid = 0; }
            }
            return "Простой";
        }
        try { GetWindowThreadProcessId(GetForegroundWindow(), out int id); using var p = Process.GetProcessById(id); string name = p.ProcessName; Remember(p, name); return name; } catch { return "Система"; }
    }
    string session = "";
    void Detail(double k, double dt, double monitor)
    {
        var end = DateTime.Now;
        if (session == "") session = "S" + end.AddSeconds(-dt).ToString("yyyyMMddHHmmss");
        string active = Active();
        extra.CardKwh ??= new();
        for (int j = 0; j < graphics.Length; j++)
        {
            if (graphics[j].Integrated) continue;
            string key = CardId(j);
            extra.CardKwh[key] = extra.CardKwh.GetValueOrDefault(key) + Energy(graphics[j].Watts, dt);
        }
        var t = end.AddSeconds(-dt);
        while (t < end)
        {
            var b = t.Date.AddHours(t.Hour + 1); if (b > end) b = end;
            double sec = (b - t).TotalSeconds, part = k * sec / dt, w = k * 3600000 / dt;
            foreach (var key in new[] { "A" + active, "H" + t.ToString("yyyyMMddHH"), session, "T" })
            {
                if (!extra.Data.TryGetValue(key, out var a) || a is not { Length: 9 }) extra.Data[key] = a = new double[] { 0, 0, 0, 99999, 0, 0, 0, 0, 0 };
                a[0] += part; a[1] += part * rate; a[2] += sec; a[3] = Math.Min(w, a[3]); a[4] = Math.Max(w, a[4]); a[5] += Energy(c, sec); a[6] += Energy(g, sec); a[7] += Energy(monitor, sec); a[8] = b.Ticks;
            }
            t = b;
        }
    }
    volatile string hardware = "Определение оборудования…", tempCpu = L("нет датчика"), tempGpu = "—";
    static List<string> Query(string type, string field, string scope = @"root\cimv2")
    {
        var l = new List<string>(); try { using var s = new ManagementObjectSearcher(scope, "SELECT * FROM " + type); using var rows = s.Get(); foreach (ManagementObject r in rows) l.Add(r[field]?.ToString()?.Trim() ?? ""); } catch { }
        return l;
    }
    public List<string> boots = new();
    void BootLog()
    {
        try
        {
            using var reader = new System.Diagnostics.Eventing.Reader.EventLogReader(new System.Diagnostics.Eventing.Reader.EventLogQuery("System", System.Diagnostics.Eventing.Reader.PathType.LogName, "*[System[Provider[@Name='Microsoft-Windows-Kernel-General'] and (EventID=12 or EventID=13)]]") { ReverseDirection = true });
            var result = new List<string>(); DateTime? end = null;
            while (result.Count < 12)
            {
                using var ev = reader.ReadEvent(); if (ev == null || ev.TimeCreated is not DateTime t) break;
                if (ev.Id == 13) end = t; else { result.Add(t.ToString("dd.MM.yy HH:mm") + "    →    " + (end?.ToString("dd.MM.yy HH:mm") ?? (result.Count == 0 ? L("сейчас") : L("нет записи")))); end = null; }
            }
            boots = result;
        }
        catch { }
    }
    bool usingHelper;
    void Sensors()
    {
        if (hardware.StartsWith("Опред"))
        {
            BootLog(); var ram = Query("Win32_PhysicalMemory", "Capacity");
            hardware = string.Join("\n", Query("Win32_Processor", "Name").Concat(Query("Win32_VideoController", "Name")).Concat(Query("Win32_BaseBoard", "Product")).Concat(Query("Win32_DiskDrive", "Model"))) + L($"\nОЗУ   {ram.Sum(x => double.TryParse(x, out double n) ? n : 0) / 1073741824:0} ГБ   ·   модулей: {ram.Count}");
        }
        if (ReadCpu()) { usingHelper = true; return; }
        if (usingHelper)
            tempCpu = L("нет датчика");
        if (usingHelper || tick % 5 == 0)
        {
            tempCpu = L("нет датчика");
            usingHelper = false; foreach (string ns in new[] { "LibreHardwareMonitor", "OpenHardwareMonitor" })
            {
                try { using var s = new ManagementObjectSearcher(@"root\" + ns, "SELECT * FROM Sensor WHERE SensorType='Temperature'"); using var rows = s.Get(); foreach (ManagementObject r in rows) if (r["Name"].ToString().Contains("CPU Package") && r["Value"] != null) { tempCpu = $"{r["Value"]:0} °C"; return; } } catch { }
            }
        }
    }

    bool requested;
    double altC = -1;
    bool ReadCpu(bool manual = false)
    {
        altC = -1; helperCards = new();
        if (preview) return false;
        try
        {
            using var map = System.IO.MemoryMappedFiles.MemoryMappedFile.OpenExisting(@"Local\WattDeskTemp" + Environment.ProcessId, System.IO.MemoryMappedFiles.MemoryMappedFileRights.Read);
            using var view = map.CreateViewAccessor(0, 0, System.IO.MemoryMappedFiles.MemoryMappedFileAccess.Read);
            float v = view.ReadSingle(0);
            long stamp = view.ReadInt64(8); if (Math.Abs(DateTime.UtcNow.Ticks - stamp) < 100000000)
            {
                altC = view.ReadSingle(16);
                int size = view.ReadInt32(20);
                if (size > 0 && size <= 65504 && view.Capacity >= size + 32)
                {
                    var bytes = new byte[size]; view.ReadArray(32, bytes, 0, size);
                    if (view.ReadInt64(8) == stamp) helperCards = System.Text.Json.JsonSerializer.Deserialize<List<Reading>>(bytes) ?? new();
                }
                if (v > 0 && v < 125) { tempCpu = $"{v:0} °C"; return true; }
            }
        }
        catch { }
        if (!requested)
        {
            requested = true;
            bool pawn = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO") != null;
            if (!manual && !(pawn && System.IO.File.Exists(System.IO.Path.Combine(AppContext.BaseDirectory, "installed.flag"))) && (!System.IO.Path.GetFullPath(AppContext.BaseDirectory).TrimEnd((char)92).Equals(System.IO.Path.Combine(dir, "Universal"), StringComparison.OrdinalIgnoreCase) || !pawn || !System.IO.File.Exists(System.IO.Path.Combine(dir, "sensor.enabled")))) return false;
            if (manual) System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "sensor.enabled"), "1");
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    var exe = System.IO.Path.Combine(AppContext.BaseDirectory, "Sensor", "WattDesk.CpuSensor.exe");
                    Process.Start(new ProcessStartInfo(exe, Environment.ProcessId.ToString()) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden });
                }
                catch { }
            });
        }
        return false;
    }
    bool off;

    Form widget, quick; Label small, big;
    Icon digits; string lastDigits;
    void Numbers()
    {
        double w = prev + monitors; string val = prev < 0 ? "—" : w.ToString("0");
        if ((extra.Digits || opt.Taskbar) && !preview && lastDigits == val)
        {
            if (ni.Icon != (extra.Digits ? digits : logo)) ni.Icon = extra.Digits ? digits : logo;
            Badge(val);
        }
        else if ((extra.Digits || opt.Taskbar) && !preview)
        {
            using var b = new Bitmap(48, 48); using var gr = Graphics.FromImage(b); gr.Clear(Color.FromArgb(13, 60, 86));
            using var font = new Font("Segoe UI", val.Length > 3 ? 16 : 21, FontStyle.Bold);
            TextRenderer.DrawText(gr, val, font, new Rectangle(-3, 0, 54, 48), Color.White, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
            lastDigits = val; var h = b.GetHicon(); var old = digits; digits = (Icon)Icon.FromHandle(h).Clone(); DestroyIcon(h); ni.Icon = extra.Digits ? digits : logo; Badge(val); old?.Dispose();
        }
        else { ni.Icon = logo; Badge(val); }
        string summary = val + L(" Вт    ·    ") + Cash(Math.Max(0, w) * rate / 1000) + L("/ч");
        if (small != null) small.Text = opt.Style == 3 ? val + " W" : summary + L("\nСегодня   ") + Cash(cost);
        if (big != null) big.Text = summary + L($"\nCPU   {c:F0} Вт     GPU   {g:F0} Вт\nМониторы   {monitors} Вт\nСегодня   {today:F3} кВт·ч    {Cash(cost)}");
    }
    Form FloatBox(int width, int height, out Label text)
    {
        var f = new Form { FormBorderStyle = FormBorderStyle.None, ShowInTaskbar = false, StartPosition = FormStartPosition.Manual, TopMost = true, ClientSize = new Size(width, height), BackColor = Color.FromArgb(26, 42, 60), ForeColor = Color.White };
        text = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 11) }; f.Controls.Add(text); return f;
    }
    void Widget()
    {
        if (preview) return;
        if (!extra.Widget) { widget?.Hide(); return; }
        if (widget == null)
        {
            widget = FloatBox(245, 76, out small); Point start = default;
            small.MouseDown += (s, e) => start = e.Location;
            small.MouseMove += (s, e) => { if (e.Button == MouseButtons.Left) { extra.X = widget.Left += e.X - start.X; extra.Y = widget.Top += e.Y - start.Y; } };
            small.DoubleClick += (s, e) => Reveal();
        }
        widget.BackColor = Color.FromArgb(new[] { 0x19324a, 0x232326, 0x07584e, 0x102739 }[opt.Style] | unchecked((int)0xff000000));
        widget.ClientSize = opt.Style == 3 ? new Size(105, 44) : new Size(245, 76);
        widget.Location = new Point(extra.X, extra.Y); if (!Screen.AllScreens.Any(x => x.WorkingArea.IntersectsWith(widget.Bounds))) widget.Location = new Point(30, 60);
        widget.Opacity = extra.Alpha / 100d; Numbers(); widget.Show();
    }
    void Quick()
    {
        if (quick == null)
        {
            quick = FloatBox(315, 194, out big);
            var btn = new Button { Dock = DockStyle.Bottom, Text = L("Открыть WattDesk  →"), Height = 42, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(24, 96, 150) }; btn.Click += (s, e) => { quick.Hide(); Reveal(); }; quick.Controls.Add(btn);
            quick.Deactivate += (s, e) => quick.Hide();
        }
        var a = Screen.FromPoint(Cursor.Position).WorkingArea; quick.Location = new Point(a.Right - quick.Width - 12, a.Bottom - quick.Height - 12); Numbers(); quick.Show(); quick.Activate();
    }
}
