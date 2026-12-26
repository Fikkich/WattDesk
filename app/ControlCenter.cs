using System;
using System.Linq;
using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
partial class MeterEngine
{
    partial class Dashboard
    {
        StackPanel center = new() { Spacing = 10 };
        UIElement[] tiles;
        static Button ActionButton(string title, Action action) { var b = new Button { Content = L(title) }; b.Click += (s, e) => action(); return b; }
        void Arrange()
        {
            home.Children.Clear();
            foreach (int i in m.opt.Order)
            {
                var item = (FrameworkElement)tiles[i];
                item.Visibility = m.opt.Hidden[i] ? Visibility.Collapsed : Visibility.Visible;
                item.Margin = new Thickness(0, Math.Max(0, (m.opt.Scale[i] - 1) * 16), 0, 0);
                if (item is Border box) box.Padding = new Thickness(14 * m.opt.Scale[i]);
                if (item is Grid grid) foreach (var b in grid.Children.OfType<Border>()) b.Padding = new Thickness(16 * m.opt.Scale[i]);
                if (i == 1 || i == 4) ((TextBlock)item).FontSize = 14 * m.opt.Scale[i];
                home.Children.Add(item);
            }
            power.FontSize = 34 * m.opt.Scale[0]; foreach (var s in sums) s.FontSize = 23 * m.opt.Scale[2];
            for (int i = 0; i < 8; i++) { watts[i].FontSize = 14 * m.opt.Scale[3]; bars[i].Foreground = m.opt.Accent ? new SolidColorBrush((Windows.UI.Color)new Windows.UI.ViewManagement.UISettings().GetColorValue(Windows.UI.ViewManagement.UIColorType.Accent)) : Brush(palette[i]); }
        }
        int[] palette = { 0x60cdff, 0x98da64, 0xc4a2ff, 0x4cdac4, 0xb7c8de, 0x67caff, 0xffbe58, 0x71d1ff };
        void Center()
        {
            var o = m.opt; center.Children.Clear();
            void Add(string label, FrameworkElement control) { var l = Label(L(label)); l.TextWrapping = TextWrapping.Wrap; center.Children.Add(Card(Row(0, l, control), 12)); }
            void Head(string title) => center.Children.Add(Label(L(title), 20));
            void Toggle(string name, bool value, Action<bool> set)
            {
                var b = new ToggleSwitch { IsOn = value, OnContent = "", OffContent = "" }; b.Toggled += (s, e) => { set(b.IsOn); m.Persist(); }; Add(name, b);
            }
            void Number(string name, double value, int min, int max, Action<double> set)
            {
                var b = new NumberBox { Minimum = min, Maximum = max, Value = value, Width = 130, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
                b.ValueChanged += (s, e) => { if (double.IsFinite(e.NewValue)) { set(e.NewValue); m.Persist(); } }; Add(name, b);
            }
            void List(string name, string[] labels, int index, Action<int> set)
            {
                var b = new ComboBox { ItemsSource = labels.Select(L).ToArray(), SelectedIndex = index }; b.SelectionChanged += (s, e) => { if (b.SelectedIndex >= 0) { set(b.SelectedIndex); m.Persist(); } }; Add(name, b);
            }
            Add("WattDesk  " + VersionText, ActionButton("Проверить обновления", () => m.CheckRelease(true)));
            Toggle("Проверять GitHub ежедневно", o.Updates, v => o.Updates = v);
            List(L("Язык"), new[] { "Русский", "Українська", "English" }, Array.IndexOf(new[] { "RU", "UK", "EN" }, o.Lang), i => { o.Lang = new[] { "RU", "UK", "EN" }[i]; m.Persist(); m.SaveData(); m.Restart(); });
            Toggle("Акцент Windows", o.Accent, v => { o.Accent = v; Arrange(); });
            Toggle("Ватты на панели задач", o.Taskbar, v => { o.Taskbar = v; m.Numbers(); });
            List("Стиль виджета", new[] { "Океан", "Графит", "Мята", "Мини" }, o.Style, i => { o.Style = i; m.Widget(); });
            Add("Компактный режим", ActionButton("Поверх окон", () => { m.extra.Widget = !m.extra.Widget || m.opt.Style != 3; m.opt.Style = 3; m.Persist(); m.Widget(); Center(); }));
            Head("Главный экран");
            var labels = new[] { "Мощность", "Температура", "Расходы", "Компоненты", "Статус" };
            foreach (int id in o.Order)
            {
                var show = new CheckBox { Content = L(labels[id]), IsChecked = !o.Hidden[id] };
                show.Click += (s, e) => { if (show.IsChecked != true && o.Hidden.Count(x => x) >= 4) { show.IsChecked = true; return; }
                    o.Hidden[id] = show.IsChecked != true; Arrange(); m.Persist(); };
                var size = new ComboBox { ItemsSource = new[] { "80%", "100%", "120%" }, SelectedIndex = (int)Math.Round(5 * (o.Scale[id] - .8)) };
                size.SelectionChanged += (s, e) => { if (size.SelectedIndex >= 0) { o.Scale[id] = .8 + .2 * size.SelectedIndex; Arrange(); m.Persist(); } };
                void Move(int by) { int n = Array.IndexOf(o.Order, id); if (n + by < 0 || n + by >= 5) return; (o.Order[n], o.Order[n + by]) = (o.Order[n + by], o.Order[n]); Arrange(); m.Persist(); Center(); }
                center.Children.Add(Card(Row(0, show, size, ActionButton("↑", () => Move(-1)), ActionButton("↓", () => Move(1))), 10));
            }
            Head("Уведомления");
            Number("CPU / GPU · °C   (0 = выкл.)", o.Heat, 0, 120, v => o.Heat = (int)v);
            Number("ПК и мониторы · Вт   (0 = выкл.)", o.Limit, 0, 10000, v => o.Limit = (int)v);
            Head("История");
            Add("Ежедневные копии", Row(-1, ActionButton("Сохранить", () => { if (!m.SaveBeforeChange()) return; System.Diagnostics.Process.Start("explorer.exe", "\"" + Path.Combine(dir, "Backups") + "\""); }), ActionButton("Импорт", m.Restore)));
            Head("Блок питания");
            var model = new TextBox { Width = 260, Text = o.Supply, PlaceholderText = "PSU" };
            model.TextChanged += (s, e) => { o.Supply = model.Text; m.Persist(); }; Add("Модель", model);
            Number("PSU · W", o.Rated, 50, 5000, v => o.Rated = v);
            Toggle("Кривая КПД", o.Curve, v => o.Curve = v);
            foreach (int j in Enumerable.Range(0, 4)) Number(new[] { "10%", "20%", "50%", "100%" }[j] + "   →   " + L("КПД") + " %", o.Efficiency[j], 1, 100, v => o.Efficiency[j] = v);
            Head("Shelly Plus / Gen 2+");
            var ip = new TextBox { PlaceholderText = "192.168.1.50", Text = o.Plug, Width = 160 };
            var info = Label(L("Только системный блок. Пустой IP отключает розетку.")); info.TextWrapping = TextWrapping.Wrap;
            Add("LAN IPv4", Row(-1, ip, ActionButton("Применить", () => { if (ip.Text != "" && !ValidPlug(ip.Text)) { info.Text = L("Неверный локальный IP"); return; } o.Plug = ip.Text; m.socket = -1; m.Persist(); info.Text = L("Сохранено"); }))); center.Children.Add(info);
        }
    }
    System.Windows.Forms.Form badge;
    void Badge(string val)
    {
        if (preview || clean) return;
        if (!opt.Taskbar) { badge?.Hide(); return; }
        if (badge == null)
        {
            badge = new System.Windows.Forms.Form { ShowInTaskbar = true, WindowState = System.Windows.Forms.FormWindowState.Minimized, ShowIcon = true };
            badge.Resize += (s, e) => { if (badge.WindowState == System.Windows.Forms.FormWindowState.Normal) { badge.WindowState = System.Windows.Forms.FormWindowState.Minimized; Reveal(); } };
        }
        badge.Text = val + " W"; badge.Icon = digits ?? logo; if (!badge.Visible) badge.Show();
    }
}

