using System;
using System.IO;
using System.Diagnostics;
using System.Collections.Generic;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
partial class MeterEngine
{
    long nextSample, lastWrite;
    void Remember(Process p, string name)
    {
        try { string path = p.MainModule?.FileName; if (Usable(path)) extra.Paths[name] = path; } catch { }
    }
    static bool Usable(string path) => !string.IsNullOrEmpty(path) && path.Length > 3 && path[1] == ':' && Path.IsPathFullyQualified(path) && Path.GetExtension(path).Equals(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(path);
    partial class Dashboard
    {
        Dictionary<string, BitmapImage> images = new(StringComparer.OrdinalIgnoreCase);
        long lookup;
        void FindApps()
        {
            if (Environment.TickCount64 < lookup) return; lookup = Environment.TickCount64 + 30000;
            foreach (var p in Process.GetProcesses()) using (p) try
                    {
                        string n = p.ProcessName; if (m.extra.Data.ContainsKey("A" + n) && (!m.extra.Paths.TryGetValue(n, out var path) || !Usable(path))) m.Remember(p, n);
                    }
                    catch { }
        }
        FrameworkElement AppIcon(string name, string path)
        {
            if (path != null) try
                {
                    if (!images.TryGetValue(path, out var src))
                    {
                        using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
                        using var bmp = icon.ToBitmap(); using var ms = new MemoryStream();
                        bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png); ms.Position = 0;
                        using var stream = ms.AsRandomAccessStream(); src = new BitmapImage(); src.SetSource(stream); images[path] = src;
                    }
                    return new Image { Source = src, Height = 32, Width = 32 };
                }
                catch { }
            return new Border { Width = 32, Height = 32, Child = Glyph(name == "Простой" ? "\uE823" : "\uE71D", 0x63bffc) };
        }
        void AppRow(string name, string sub, string price)
        {
            m.extra.Paths.TryGetValue(name, out string path); if (!Usable(path)) path = null;
            var folder = new Button { Content = Glyph("\uE838", 0x54b8f4), IsEnabled = path != null };
            ToolTipService.SetToolTip(folder, path == null ? L("Путь недоступен. Откройте программу для определения файла.") : L("Показать в Проводнике\n") + path);
            folder.Click += (s, e) =>
            {
                try
                {
                    if (!Usable(path)) throw new IOException();
                    Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select,\"" + path + "\"") { UseShellExecute = false });
                }
                catch { folder.IsEnabled = false; ToolTipService.SetToolTip(folder, L("Файл недоступен")); }
            };
            var title = Label(name, 16); title.TextTrimming = TextTrimming.CharacterEllipsis;
            more.Children.Add(Card(Row(1, AppIcon(name, path), new StackPanel { Children = { title, Label(sub, 13, .75) } }, Label(price, 16), folder), 12));
        }
        void Speed()
        {
            var choices = new[] { 1, 2, 3, 5, 10, 15 }; var combo = new ComboBox { Width = 110 };
            foreach (int n in choices) combo.Items.Add(n + L(" с"));
            combo.SelectedIndex = Array.IndexOf(choices, m.extra.Interval);
            combo.SelectionChanged += (s, e) => { if (combo.SelectedIndex < 0) return; m.extra.Interval = choices[combo.SelectedIndex]; m.nextSample = 0; m.SaveData(); Update(); };
            settings.Children.Insert(0, Card(Row(0, Label(L("Интервал обновления")), combo)));
        }
    }
}
