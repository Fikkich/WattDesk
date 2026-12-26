using System;
using System.Linq;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Diagnostics;
using System.Windows.Forms;
partial class MeterEngine
{
    public class Options
    {
        public string Lang { get; set; } = "RU";
        public int Style { get; set; }
        public bool Accent { get; set; } = true;
        public bool Taskbar { get; set; }
        public int[] Order { get; set; } = new[] { 0, 1, 2, 3, 4 };
        public double[] Scale { get; set; } = new double[] { 1, 1, 1, 1, 1 };
        public bool[] Hidden { get; set; } = new bool[5];
        public bool Curve { get; set; }
        public double[] Efficiency { get; set; } = new double[] { 83, 89, 91, 87 };
        public double Rated { get; set; } = 650;
        public string Supply { get; set; } = "";
        public int Heat { get; set; } = 90;
        public int Limit { get; set; } = 500;
        public string Plug { get; set; } = "";
        public DateTime LaterUntil { get; set; }
        public bool Updates { get; set; } = true;
    }
    Options opt = new();
    static string prefs => Path.Combine(dir, "options.json");
    void Persist() { if (clean || preview) return; try { File.WriteAllText(prefs + ".tmp", JsonSerializer.Serialize(opt)); File.Move(prefs + ".tmp", prefs, true); } catch { fail = true; } }
    static bool ValidPlug(string ip)
    {
        if (!IPAddress.TryParse(ip, out var a)) return false; var b = a.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] <= 31);
    }
    static readonly HttpClient local = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }) { Timeout = TimeSpan.FromSeconds(2), MaxResponseContentBufferSize = 65536 };
    volatile float socket = -1; long sampled;
    void Plug()
    {
        var ip = opt.Plug; if (!ValidPlug(ip) || clean || preview) return;
        try
        {
            using var data = JsonDocument.Parse(local.GetStringAsync("http://" + IPAddress.Parse(ip) + "/rpc/Switch.GetStatus?id=0").GetAwaiter().GetResult());
            float w = data.RootElement.GetProperty("apower").GetSingle();
            if (opt.Plug == ip && float.IsFinite(w) && w >= 0 && w <= 10000) { socket = w; sampled = Environment.TickCount64; }
        }
        catch { }
    }
    bool Real => socket >= 0 && opt.Plug != "" && Environment.TickCount64 - sampled < Math.Max(5000, extra.Interval * 1500);
    double DC => c + g + cfg.Take(4).Sum();
    double Efficiency
    {
        get
        {
            if (!opt.Curve) return cfg[4]; double[] points = { 10, 20, 50, 100 }; double load = DC * 100 / opt.Rated; var a = opt.Efficiency;
            for (int i = 1; i < 4; i++) if (load <= points[i]) return a[i - 1] + (a[i] - a[i - 1]) * Math.Max(0, (load - points[i - 1]) / (points[i] - points[i - 1])); return a[3];
        }
    }
    long warning; DateTime copied;
    void Snapshot(bool force = false)
    {
        if (preview || clean || !File.Exists(file) || (!force && copied == DateTime.Today)) return;
        try
        {
            var root = Path.Combine(dir, "Backups"); Directory.CreateDirectory(root);
            var dest = Path.Combine(root, DateTime.Now.ToString(force ? "yyyyMMdd-HHmmss-fff'.wdbackup'" : "yyyyMMdd'.wdbackup'", ci));
            if (!File.Exists(dest)) { File.Copy(file, dest); if (File.Exists(prefs)) File.Copy(prefs, dest + ".json", true); }
            copied = DateTime.Today;
        }
        catch { fail = true; }
    }
    bool SaveBeforeChange()
    {
        Accumulate();
        SaveData();
        if (!fail && File.Exists(file))
        {
            Snapshot(true);
            if (!fail) return true;
        }
        MessageBox.Show(L("Не удалось создать резервную копию. Операция отменена."), "WattDesk");
        return false;
    }
    void Restore()
    {
        using var dlg = new OpenFileDialog { Filter = "WattDesk|*.wdbackup;*.txt", InitialDirectory = Path.Combine(dir, "Backups") };
        if (dlg.ShowDialog() != DialogResult.OK) return;
        try
        {
            var path = dlg.FileName; if (new FileInfo(path).Length > 67108864) throw new Exception();
            var a = File.ReadAllLines(path); if (a.Length != 23 || !DateTime.TryParseExact(a[3], "yyyyMMdd", ci, 0, out _) || !DateTime.TryParseExact(a[6], "dd.MM.yyyy", ci, 0, out _)) throw new Exception();
            foreach (int i in new[] { 0, 1, 2, 4, 5, 10, 11, 12, 13, 14, 18 }) if (!double.TryParse(a[i], System.Globalization.NumberStyles.Float, ci, out double n) || !double.IsFinite(n) || n < 0) throw new Exception();
            var e = JsonSerializer.Deserialize<Extra>(a[22]); if (e.Data.Keys.Any(x => x.Length < 1 || x[0] == 'S' && !DateTime.TryParseExact(x.Substring(1), "yyyyMMddHHmmss", ci, 0, out _)) || e.Data.Any(x => x.Value.Length != 9 || x.Value[8] < 0 || x.Value[8] >= DateTime.MaxValue.Ticks || x.Value.Any(y => !double.IsFinite(y))) || e.Theme < 0 || e.Theme > 2 || e.Interval < 1 || e.Interval > 15 || e.Alpha < 35 || e.Alpha > 100) throw new Exception();
            if (!codes.Contains(a[16]) || !codes.Contains(a[17]) || double.Parse(a[18], ci) > 100000 || !Valid(Array.IndexOf(codes, a[17]))) throw new Exception(); e.Paths = new(); a[22] = JsonSerializer.Serialize(e);
            if (JsonSerializer.Deserialize<System.Collections.Generic.SortedDictionary<DateTime, double[]>>(a[19]).Any(x => x.Value.Length != 2) || JsonSerializer.Deserialize<System.Collections.Generic.SortedDictionary<DateTime, double>>(a[20]) == null || !DateTime.TryParse(a[21], ci, 0, out _)) throw new Exception();
            if (MessageBox.Show(L("Заменить историю и настройки счётчика? Текущая история будет сохранена."), "WattDesk", MessageBoxButtons.YesNo) != DialogResult.Yes) return;
            if (!SaveBeforeChange()) return; File.WriteAllLines(file + ".restore", a); File.Replace(file + ".restore", file, file + ".bak");
            Restart();
        }
        catch { MessageBox.Show(L("Не удалось импортировать файл.")); }
    }
    void Restart() { Process.Start(Environment.ProcessPath, "--restart " + Environment.ProcessId); quitting = true; timer.Stop(); ni.Visible = false; app.Exit(); }
    void BackgroundWork()
    {
        if (preview || clean) return;
        Snapshot();
        int T(string s) => int.TryParse(s.Split(' ')[0], out int v) ? v : 0;
        if (Environment.TickCount64 > warning)
        {
            string msg = "";
            if (opt.Heat > 0 && Math.Max(T(tempCpu), T(tempGpu)) >= opt.Heat) msg = $"CPU {tempCpu}   GPU {tempGpu}";
            if (opt.Limit > 0 && prev + monitors >= opt.Limit) msg += "   " + (prev + monitors).ToString("0") + " W";
            if (msg != "") { ni.ShowBalloonTip(8000, "WattDesk", msg, ToolTipIcon.Warning); warning = Environment.TickCount64 + 300000; }
        }
        if (opt.Updates && DateTime.UtcNow >= opt.LaterUntil && DateTime.Now >= nextCheck) CheckRelease(false);
    }
    DateTime nextCheck; bool checking;
    public const string Repo = "Fikkich/WattDesk";
    public const string VersionText = "2.3.1";
    async void CheckRelease(bool manual)
    {
        if (preview || clean || quitting) return;
        if (checking)
        {
            if (manual) MessageBox.Show(L("Проверка или загрузка уже выполняется."), "WattDesk");
            return;
        }
        bool accepted = false, launched = false;
        UpdateWindow prompt = null;
        string dest = null;
        checking = true; nextCheck = DateTime.Now.AddHours(24);
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(8) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("WattDesk/" + VersionText);
            using var doc = JsonDocument.Parse(await client.GetStringAsync("https://api.github.com/repos/" + Repo + "/releases/latest"));
            var root = doc.RootElement; string tag = root.GetProperty("tag_name").GetString();
            if (quitting) return;
            if (!Version.TryParse(tag.TrimStart('v'), out var version)) throw new InvalidDataException();
            if (version <= new Version(VersionText))
            {
                if (manual) MessageBox.Show(L("Установлена последняя версия."), "WattDesk"); return;
            }
            var asset = root.GetProperty("assets").EnumerateArray().First(x => x.GetProperty("name").GetString() == "WattDesk-Setup-x64.exe");
            var sha = asset.GetProperty("digest").GetString();
            if (sha == null || !sha.StartsWith("sha256:") || sha.Length != 71) throw new Exception();
            var body = root.GetProperty("body").GetString() ?? "";
            var size = asset.GetProperty("size").GetInt64();
            if (size <= 0 || size > 1073741824) throw new InvalidDataException();
            dashboard ??= new Dashboard(this);
            prompt = new UpdateWindow(extra.Theme, version.ToString(), body, size);
            if (!await prompt.Answer)
            {
                opt.LaterUntil = DateTime.UtcNow.AddHours(24);
                Persist();
                return;
            }
            accepted = true;
            prompt.Report(0, size);
            dest = Path.Combine(Path.GetTempPath(), "WattDesk-" + Guid.NewGuid() + ".exe");
            using (var input = await client.GetStreamAsync("https://github.com/" + Repo + "/releases/download/" + Uri.EscapeDataString(tag) + "/WattDesk-Setup-x64.exe"))
            using (var output = new FileStream(dest, FileMode.CreateNew, FileAccess.Write, FileShare.None, 131072, true))
            {
                var buffer = new byte[131072];
                long done = 0, lastProgress = 0;
                int n;
                while ((n = await input.ReadAsync(buffer)) > 0)
                {
                    done += n;
                    if (quitting || done > size) throw new InvalidDataException();
                    await output.WriteAsync(buffer.AsMemory(0, n));
                    if (Environment.TickCount64 - lastProgress >= 120)
                    {
                        lastProgress = Environment.TickCount64;
                        prompt.Report(done, size);
                    }
                }
                if (done != size) throw new EndOfStreamException();
            }
            prompt.Report(size, size);
            using (var input = File.OpenRead(dest)) if (!Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(input)).Equals(sha.Substring(7), StringComparison.OrdinalIgnoreCase)) throw new Exception();
            if (quitting || !SaveBeforeChange()) return;
            Process.Start(new ProcessStartInfo(dest, "/VERYSILENT /NORESTART /UPDATE=1") { UseShellExecute = true }); launched = true; Quit();
        }
        catch
        {
            if (!accepted) nextCheck = DateTime.Now.AddMinutes(30);
            if (!quitting && (manual || accepted))
                MessageBox.Show(L("Не удалось проверить или установить обновление."), "WattDesk");
        }
        finally
        {
            checking = false;
            if (accepted && !quitting) prompt?.Finish();
            if (!launched && dest != null) try { File.Delete(dest); } catch (Exception ex) { Debug.WriteLine(ex.Message); }
        }
    }
}
