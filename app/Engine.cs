using System.Text.Json;
using System.Linq;
using System;
using System.Windows.Forms;
using System.Management;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Globalization;
using System.IO;
using Microsoft.Win32;
using System.Collections.Generic;
using System.Diagnostics;
partial class MeterEngine : Form
{
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint id, out IntPtr dev);
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr dev, out uint power);
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [DllImport("user32.dll")] static extern IntPtr RegisterPowerSettingNotification(IntPtr h, ref Guid g, int flags);
    [DllImport("user32.dll")] static extern bool UnregisterPowerSettingNotification(IntPtr h);
    [DllImport("kernel32.dll")] static extern bool QueryUnbiasedInterruptTime(out ulong ticks);
    [DllImport("user32.dll")] static extern bool DestroyIcon(IntPtr h);
    static string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WattDesk"), file = Path.Combine(dir, "usage.txt");
    static bool clean;
    bool estC, estG;
    static CultureInfo ci = CultureInfo.InvariantCulture;
    static EventWaitHandle open, stop;
    static double cpu()
    {
        try
        {
            using (var s = new ManagementObjectSearcher("SELECT Name,Power FROM Win32_PerfFormattedData_PowerMeterCounter_EnergyMeter WHERE Name='RAPL_Package0_PKG'"))
            using (var rows = s.Get()) { foreach (ManagementObject m in rows) { double v = Convert.ToDouble(m["Power"]) / 1000; if (v > 0 && v < 500) return v; } }
        }
        catch { }
        return -1;
    }
    static bool init;
    [STAThread]
    static void Main(string[] args)
    {
        string cmd = args.Length == 0 ? "" : args[0];
        if (cmd == "--restart" && args.Length == 2 && int.TryParse(args[1], out int pid)) try { Process.GetProcessById(pid).WaitForExit(8000); } catch { }
        clean = cmd == "--clean-test";
        if (clean) { dir = Path.Combine(Path.GetTempPath(), "WD-" + Guid.NewGuid()); file = Path.Combine(dir, "usage.txt"); }
        Directory.CreateDirectory(dir);
        preview = cmd == "--demo"; if (preview && args.Length > 1) language = args[1];
        if (preview) { dir = Path.Combine(Path.GetTempPath(), "WattDeskDemo" + Guid.NewGuid()); Directory.CreateDirectory(dir); file = Path.Combine(dir, "demo.txt"); }
        string suffix = clean ? ".clean" : preview ? ".check" : "";
        open = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\WattDesk.Show" + suffix);
        stop = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\WattDesk.Stop" + suffix);
        bool first;
        using (var m = new Mutex(true, "Local\\WattDesk.Instance" + suffix, out first))
        {
            if (!first) { if (cmd == "--exit") stop.Set(); else if (cmd != "--tray") open.Set(); return; }
            if (cmd == "--exit") return;
            Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false);

            AppDomain.CurrentDomain.UnhandledException += (o, e) => File.WriteAllText(Path.Combine(dir, "native-error.txt"), e.ExceptionObject.ToString());
            WinRT.ComWrappersSupport.InitializeComWrappers();
            Microsoft.UI.Xaml.Application.Start(_ =>
            {
                SynchronizationContext.SetSynchronizationContext(new Microsoft.UI.Dispatching.DispatcherQueueSynchronizationContext(Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread()));
                app = new Desk.NativeApp(cmd);
            });
        }
    }
    static double Energy(double watts, double seconds) { return watts * seconds / 3600000; }
    NotifyIcon ni = new NotifyIcon();
    Icon logo;
    System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    IntPtr reg;
    double c = -1, g = -1, rate = 4.32, all, money, today, cost, prev = -1, lastMonitor = 0;
    int monitors;
    string day = DateTime.Now.ToString("yyyyMMdd", ci), since = DateTime.Now.ToString("dd.MM.yyyy", ci);
    bool quitting, fail, busy;
    ulong last;
    int tick;
    List<float> hist = new List<float>();

    double[] cfg = { 25, 12, 9, 6, 88 };
    double Wall() { return Real ? socket : c < 0 || g < 0 ? -1 : DC * 100 / Efficiency; }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    static bool preview;

    bool recovering;
    bool LoadData(string path)
    {
        try
        {
            var a = File.ReadAllLines(path); if (a.Length < 7 || !DateTime.TryParseExact(a[3], "yyyyMMdd", ci, 0, out _) ||
                !DateTime.TryParseExact(a[6], "dd.MM.yyyy", ci, 0, out _)) return false;
            if (a.Length < 23 && path == file && File.Exists(file + ".bak") && File.ReadAllLines(file + ".bak").Length == 23) return false;
            double v = double.Parse(a[0], ci), p = double.Parse(a[1], ci), r = double.Parse(a[2], ci), t = double.Parse(a[4], ci), k = double.Parse(a[5], ci);
            if (!double.IsFinite(v+p+r+t+k) || Math.Min(Math.Min(v,p), Math.Min(r,Math.Min(t,k))) < 0) return false;
            all = v; money = p; rate = r; day = a[3]; today = t; cost = k; since = a[6];
            if (a.Length >= 15) for (int i = 0; i < 5; i++) { double z = double.Parse(a[10 + i], ci); if (z >= (i == 4 ? 1 : 0) && z <= (i == 4 ? 100 : 999)) cfg[i] = z; }
            if (a.Length > 16) currency = Math.Max(0, Array.IndexOf(codes, a[16])); ReadLedger(a);
            if (!double.IsFinite(price) || price < 0 || days == null || uptime == null ||
                days.Values.Any(x => x is not { Length: 2 })) return false;
            extra = a.Length > 22 ? JsonSerializer.Deserialize<Extra>(a[22]) : new Extra();
            if (extra?.Data == null || extra.Data.Any(x => !ValidRecord(x.Key, x.Value))) return false;
            extra.Paths ??= new();
            extra.CardKwh ??= new();
            extra.Interval = Math.Clamp(extra.Interval, 1, 15);
            recovering = path != file;
            return true;
        }
        catch { return false; }
    }
    void SaveData()
    {
        try
        {
            var a = new string[] { all.ToString("R", ci), money.ToString("R", ci), rate.ToString("R", ci), day, today.ToString("R", ci), cost.ToString("R", ci), since, c.ToString(ci), g.ToString(ci), monitors.ToString() };
            var lines = new List<string>(a); foreach (double v in cfg) lines.Add(v.ToString(ci)); lines.Add(Wall().ToString(ci)); lines.Add(codes[currency]); WriteLedger(lines); lines.Add(JsonSerializer.Serialize(extra)); File.WriteAllLines(file + ".new", lines);
            if (File.Exists(file)) File.Replace(file + ".new", file, recovering ? file + ".invalid" : file + ".bak");
            else File.Move(file + ".new", file);
            recovering = false; fail = false;
        }
        catch { fail = true; }
    }
    public MeterEngine()
    {
        if ((File.Exists(file) || File.Exists(file + ".bak")) && !LoadData(file) && !LoadData(file + ".bak")) { MessageBox.Show(L("Не удалось прочитать историю WattDesk. Файлы сохранены.")); Environment.Exit(1); }
        AutoScaleMode = AutoScaleMode.None; Text = "WattDesk"; BackColor = Clr(0x202020); ForeColor = Color.White; DoubleBuffered = true;
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false; StartPosition = FormStartPosition.CenterScreen; ClientSize = new Size(824, 636);
        try { if (File.Exists(prefs)) opt = JsonSerializer.Deserialize<Options>(File.ReadAllText(prefs)) ?? new(); } catch { }
        if (!preview && !clean && !File.Exists(file) && !File.Exists(file + ".bak") && !File.Exists(prefs))
        {
            opt.SetupPending = true;
            Persist();
        }
        if (!preview) language = opt.Lang; else opt.Lang = language;
        if (opt.Order is not { Length: 5 } || !System.Linq.Enumerable.SequenceEqual(System.Linq.Enumerable.OrderBy(opt.Order, x => x), new[] { 0, 1, 2, 3, 4 }))
            opt.Order = new[] { 0, 1, 2, 3, 4 };
        if (opt.Scale is not { Length: 5 } || Array.Exists(opt.Scale, x => x < .79 || x > 1.21))
            opt.Scale = new double[] { 1, 1, 1, 1, 1 };
        if (opt.Hidden is not { Length: 5 } || Array.TrueForAll(opt.Hidden, x => x)) opt.Hidden = new bool[5];
        if (opt.Efficiency is not { Length: 4 } || Array.Exists(opt.Efficiency, x => x < 1 || x > 100))
            opt.Efficiency = new double[] { 83, 89, 91, 87 };
        opt.Rated = Math.Clamp(opt.Rated, 50, 5000);
        opt.Style = Math.Clamp(opt.Style, 0, 3);
        monitors = Screens(); lastMonitor = monitors;
        if (!File.Exists(file) || opt.SetupPending) measured = DateTime.Now; RecoverTime(); InitRates(); Bill(); logo = new Icon(Path.Combine(AppContext.BaseDirectory, "Watt.ico"), 32, 32);
        Icon = logo; ni.Icon = logo; ni.Text = "WattDesk"; ni.Visible = !preview && !opt.SetupPending; AfterUpdate();
        var menu = new ContextMenuStrip(); menu.Items.Add(L("Открыть WattDesk"), null, (o, e) => Reveal()); menu.Items.Add(L("Изменить тариф"), null, (o, e) => Tariff()); menu.Items.Add(L("Выход"), null, (o, e) => Quit());
        menu.Items.Add(L("Подключить датчик CPU"), null, (o, e) => { requested = false; ReadCpu(true); }); ni.ContextMenuStrip = menu; ni.MouseClick += (o, e) => { if (e.Button == MouseButtons.Left) Quick(); };
        if (!preview && !clean) RefreshRates(); Widget(); if (preview) { Demo(); Reveal(); return; }
        if (clean) { var test = new System.Windows.Forms.Timer { Interval = 6500 }; test.Tick += (o, e) => { test.Stop(); SaveData(); File.WriteAllText(Path.Combine(Path.GetTempPath(), "wd-test-result.txt"), file + " " + prev + " " + estC + " " + estG + " " + all + " " + fail); Quit(); }; test.Start(); }
        var h = Handle; Guid id = new Guid("6fe69556-704a-47a0-8f24-c28d936fda47"); reg = RegisterPowerSettingNotification(h, ref id, 0);
        timer.Interval = 500; timer.Tick += (o, e) => { if (stop.WaitOne(0)) { Quit(); return; } if (open.WaitOne(0)) Reveal(); Schedule(); }; timer.Start(); nextSample = Environment.TickCount64 + Math.Clamp(extra.Interval, 1, 15) * 1000; Poll();
    }
    Dashboard dashboard;
    static Desk.NativeApp app;
    void Reveal() { if (opt.SetupPending) { ShowSetup(); return; } dashboard ??= new Dashboard(this); dashboard.ShowWindow(); }
    void Tariff() { Reveal(); dashboard?.Settings(); }
    void Quit() { if (quitting) return; quitting = true; timer.Stop(); Accumulate(); SaveData(); ni.Visible = false; ni.Dispose(); if (reg != IntPtr.Zero) UnregisterPowerSettingNotification(reg); app.Exit(); }
    protected override void OnFormClosing(FormClosingEventArgs e) { if (e.CloseReason == CloseReason.UserClosing && !quitting) { e.Cancel = true; Hide(); } else Quit(); }
    protected override void OnResize(EventArgs e) { base.OnResize(e); if (WindowState == FormWindowState.Minimized) Hide(); }
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x7e) { nextDisplayCheck = 0; refreshDevices = 0; nextSample = 0; }
        if (m.Msg == 0x218 && m.WParam.ToInt32() == 0x8013 && m.LParam != IntPtr.Zero) { Accumulate(); off = Marshal.ReadInt32(m.LParam, 20) == 0; monitors = Screens(); lastMonitor = monitors; }
        if (m.Msg == 0x11 || m.Msg == 0x16 || (m.Msg == 0x218 && m.WParam.ToInt32() == 4)) { Accumulate(); SaveData(); session = ""; prev = -1; }
        base.WndProc(ref m);
    }
    void Accumulate()
    {
        ulong now; QueryUnbiasedInterruptTime(out now);
        double dt = (now - last) / 10000000.0; last = now;
        if (opt.SetupPending) { measured = DateTime.Now; prev = Wall(); lastMonitor = monitors; return; }
        TickTime(dt);
        string d = DateTime.Now.ToString("yyyyMMdd", ci); bool rollover = d != day; if (rollover) { Record(); today = cost = 0; day = d; }
        double value = Wall();
        if (!preview && dt > 0 && dt < 30 && prev >= 0 && value >= 0)
        {
            double k = Energy((prev + value) * .5 + lastMonitor, dt); Detail(k, dt, lastMonitor); all += k; money += k * rate;
            if (rollover && days.TryGetValue(Current.AddDays(-1), out var old))
            {
                double prior = k * Math.Clamp(1 - DateTime.Now.TimeOfDay.TotalSeconds / dt, 0, 1); old[0] += prior; old[1] += prior * rate; k -= prior;
            }
            today += k; cost += k * rate;
        }
        lastMonitor = monitors; prev = value;
    }
    bool idlePolling;
    void Schedule()
    {
        long now = Environment.TickCount64;
        bool idle = NoInput() && !Working;
        if (idle != idlePolling) { nextSample = now; idlePolling = idle; }
        if (now < nextSample || busy) return;
        tick++;
        nextSample = now + (idle ? 15 : Math.Clamp(extra.Interval, 1, 15)) * 1000;
        Poll();
    }
    void Poll()
    {
        if (busy) return; busy = true;
        ThreadPool.QueueUserWorkItem(o =>
        {
            int worker = 0;
            try { if (!clean && !NeedsSetup && NoInput()) worker = BusyProcess(); } catch { }
            double a = -1; CardPower[] cards = Array.Empty<CardPower>(); try { if (!clean) { a = cpu(); Sensors(); cards = ReadGraphics(); Plug(); if (a < 0) a = altC; } } catch { }
            try
            {
                BeginInvoke((Action)(() =>
                {
                    if (quitting) return; busy = false;
                    UpdateActivity(NoInput(), worker, extra.Interval, Environment.TickCount64);
                    estC = !double.IsFinite(a) || a <= 0; graphics = cards; estG = cards.Length == 0 || cards.Any(v => v.Estimate); c = estC ? extra.CpuFallback : a; g = cards.Length == 0 ? extra.GpuFallback : cards.Sum(v => v.Watts);
                    double hottest = cards.Select(v => v.Temperature).DefaultIfEmpty(-1).Max();
                    tempGpu = hottest > 0 ? $"{hottest:0} °C" : "—"; monitors = Screens(); Accumulate(); if (opt.SetupPending) return; Numbers(); BackgroundWork(); if (lastWrite == 0 || Environment.TickCount64 - lastWrite >= (idlePolling ? 60000 : 30000)) { lastWrite = Environment.TickCount64; SaveData(); }
                    hist.Add((float)(prev < 0 ? 0 : prev + monitors)); if (hist.Count > 100) hist.RemoveAt(0);
                    if (!clean) RefreshRates();
                    ni.Text = prev < 0 ? L("WattDesk • датчик недоступен") : L($"{prev + monitors:F0} Вт  •  сегодня {Cash(cost)}  •  всего {Cash(money)}");
                    if (dashboard?.VisibleNow == true) dashboard.Update();
                }));
            }
            catch (InvalidOperationException) { }
        });
    }
    static Color Clr(int col) { return Color.FromArgb(255, (col >> 16) & 255, (col >> 8) & 255, col & 255); }
}



