using System;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Animation;
using Microsoft.UI.Windowing;
partial class MeterEngine
{
    partial class Dashboard
    {
        StackPanel more = new() { Spacing = 10 };
        DateTime selected = DateTime.Today;
        int page;
        TextBlock thermal = Label("");
        void Setup()
        {
            Speed();
            string[] tabs = { L("Программы"), L("Календарь"), L("Сеансы"), L("Оборудование") };
            int i = 0; foreach (var t in tabs) nav.MenuItems.Add(new NavigationViewItem { Content = t, Icon = Glyph(new[] { "\uE71D", "\uE787", "\uE823", "\uE950" }[i++], 0x68bff1) });
            nav.MenuItems.Add(new NavigationViewItem { Content = L("Управление"), Icon = Glyph("\uE9E9", 0x62cefb) });
            var theme = new ComboBox { Items = { L("Как в Windows"), L("Светлая"), L("Тёмная") }, SelectedIndex = m.extra.Theme };
            var widget = new ToggleSwitch { IsOn = m.extra.Widget, OnContent = "", OffContent = "" }; var icon = new ToggleSwitch { IsOn = m.extra.Digits, OnContent = "", OffContent = "" };
            var alpha = new Slider { Minimum = 35, Maximum = 100, Value = m.extra.Alpha, Width = 140 };
            settings.Children.Add(Card(Row(0, Label(L("Оформление")), theme)));
            settings.Children.Add(Card(Row(0, Label(L("Ватты в трее")), icon)));
            settings.Children.Add(Card(Row(0, Label(L("Виджет • непрозрачность")), alpha, widget)));
            theme.SelectionChanged += (o, e) => { m.extra.Theme = theme.SelectedIndex; Theme(); };
            widget.Toggled += (o, e) => { m.extra.Widget = widget.IsOn; m.Widget(); };
            alpha.ValueChanged += (o, e) => { m.extra.Alpha = (int)alpha.Value; if (m.widget != null) m.widget.Opacity = alpha.Value / 100; };
            icon.Toggled += (o, e) => { m.extra.Digits = icon.IsOn; m.Numbers(); };
            void Field(string name, double val, Action<double> change)
            {
                var box = new NumberBox { Width = 115, Minimum = 0, Maximum = 1500, Value = val, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact };
                box.ValueChanged += (o, e) => { if (double.IsFinite(e.NewValue)) change(e.NewValue); };
                settings.Children.Add(Card(Row(0, Label(name), box, Label(L("Вт")))));
            }
            Field(L("CPU без датчика"), m.extra.CpuFallback, v => m.extra.CpuFallback = v);
            Field(L("На одну дискретную GPU без датчика"), m.extra.GpuFallback, v => m.extra.GpuFallback = v);
            Field(L("Один экран"), m.extra.ScreenWatts, v => m.extra.ScreenWatts = (int)v);
            var connect = new Button { Content = L("Подключить аппаратные датчики (UAC)") };
            connect.Click += (o, e) => { m.requested = false; m.ReadCpu(true); }; settings.Children.Add(connect);
            if (!preview && !clean)
            {
                var startup = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "WattDesk.lnk");
                var auto = new ToggleSwitch { IsOn = System.IO.File.Exists(startup), OnContent = "", OffContent = "" };
                var msg = Label(L("Запускать при входе в Windows"));
                auto.Toggled += (o, e) =>
                {
                    try
                    {
                        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
                        dynamic shortcut = shell.CreateShortcut(startup);
                        if (auto.IsOn) { shortcut.TargetPath = Environment.ProcessPath; shortcut.WorkingDirectory = AppContext.BaseDirectory; shortcut.Arguments = "--tray"; shortcut.Save(); }
                        else if (System.IO.Path.GetFileName((string)shortcut.TargetPath) == "WattDesk.exe") System.IO.File.Delete(startup);
                    }
                    catch { msg.Text = L("Не удалось изменить автозапуск"); }
                };
                settings.Children.Add(Card(Row(0, msg, auto)));
            }
            home.Children.Insert(1, thermal);
            nav.ActualThemeChanged += (o, e) => AppWindow.TitleBar.PreferredTheme = nav.ActualTheme == ElementTheme.Light ? TitleBarTheme.Light : TitleBarTheme.Dark;
            Theme();
        }
        void Theme() { nav.RequestedTheme = (ElementTheme)m.extra.Theme; }
        void More()
        {
            more.Children.Clear();
            void Info(string t) { var a = Label(t, 14, .86); a.TextWrapping = TextWrapping.Wrap; more.Children.Add(a); }
            void Entry(string t, string sub, string right) { var label = Label(t, 16); label.TextTrimming = TextTrimming.CharacterEllipsis; more.Children.Add(Card(Row(0, new StackPanel { Children = { label, Label(sub, 13, .75) } }, Label(right, 16)), 12)); }
            string Usage(double[] a) => Clock(a[2] / 3600) + L($"    ·    {a[0]:N4} кВт·ч");
            var data = m.extra.Data;
            if (page == 3)
            {
                FindApps();
                Info(L("Расход ПК учитывается по активному окну. Через 5 минут без ввода он относится к программе с высокой нагрузкой на CPU или GPU. Если такой программы нет, учитывается простой."));
                if (!data.ContainsKey("AПростой")) Entry(L("Простой"), L("0 мин"), m.Cash(0));
                foreach (var x in data.Where(x => x.Key.StartsWith("A")).OrderByDescending(x => x.Value[0])) AppRow(x.Key.Substring(1), Usage(x.Value), m.Cash(x.Value[1]));
            }
            if (page == 5)
            {
                Info(L("Включения и выключения по журналу Windows"));
                foreach (var item in m.boots.Take(12)) Info(item);
                Info(L("Расход за сеансы WattDesk с обновления. Сон и перезапуск счётчика разделяют сеансы."));
                foreach (var x in data.Where(x => x.Key.StartsWith("S")).OrderByDescending(x => x.Key))
                {
                    var a = DateTime.ParseExact(x.Key.Substring(1), "yyyyMMddHHmmss", ci);
                    Entry($"{a:dd.MM.yy HH:mm}   →   " + (x.Key == m.session ? L("сейчас") : new DateTime((long)x.Value[8]).ToString("dd.MM.yy HH:mm")), Usage(x.Value), m.Cash(x.Value[1]));
                }
            }
            if (page == 6)
            {
                Info(thermal.Text);
                for (int j = 0; j < m.graphics.Length; j++)
                {
                    var gpu = m.graphics[j];
                    var heat = gpu.Temperature > 0 ? $"   ·   {gpu.Temperature:0} °C" : "";
                    double kwh = 0;
                    m.extra.CardKwh?.TryGetValue(m.CardId(j), out kwh);
                    var detail = gpu.Integrated ? L("Встроенная • учёт в CPU") : L("Дискретная") + "  ·  " + kwh.ToString("N4") + " " + L("кВт·ч");
                    Entry($"GPU {j + 1}   {gpu.Name}", detail + heat, gpu.Integrated ? "—" : (gpu.Estimate ? "≈ " : "") + W(gpu.Watts));
                }
                more.Children.Add(Card(Label(m.hardware.StartsWith("Опред") ? L(m.hardware) : m.hardware)));
                Info(L("С обновления • мощность из розетки и энергия компонентов до потерь БП"));
                if (data.TryGetValue("T", out var v))
                {
                    Entry(L("Мощность"), L($"Мин. {v[3]:F1} Вт    ·    Макс. {v[4]:F1} Вт"), L($"Средняя {v[0] * 3600000 / v[2]:F1} Вт"));
                    for (int j = 0; j < 3; j++) Entry(new[] { L("Процессор"), L("Видеокарта"), L("Мониторы") }[j], L($"{v[j + 5]:N4} кВт·ч"), L($"{v[j + 5] * 3600000 / v[2]:N1} Вт"));
                }
            }
            if (page != 4) return;
            var now = m.Current; var month = new DateTime(selected.Year, selected.Month, 1);
            var left = new Button { Content = "‹", IsEnabled = month > m.First }; var right = new Button { Content = "›", IsEnabled = month.AddMonths(1) <= now };
            left.Click += (s, e) => { selected = month.AddDays(-1); More(); }; right.Click += (s, e) => { selected = month.AddMonths(1); More(); };
            more.Children.Add(Row(0, Label(month.ToString("MMMM yyyy", new System.Globalization.CultureInfo(language == "UK" ? "uk-UA" : language == "EN" ? "en-US" : "ru-RU")), 21), left, right));
            var cal = new Grid { ColumnSpacing = 4, RowSpacing = 4 };
            for (int j = 0; j < 7; j++) { cal.ColumnDefinitions.Add(new ColumnDefinition()); cal.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); var h = Label(new[] { L("Пн"), language == "EN" ? "Tu" : "Вт", L("Ср"), L("Чт"), L("Пт"), L("Сб"), L("Вс") }[j]); Grid.SetColumn(h, j); cal.Children.Add(h); }
            double peak = Math.Max(.001, m.days.Values.Max(x => x[0]));
            for (var d = month; d < month.AddMonths(1); d = d.AddDays(1))
            {
                var date = d; int index = ((int)month.DayOfWeek + 6) % 7 + d.Day - 1;
                double k = m.Sum(d, d.AddDays(1))[0]; var b = new Button { Content = d.Day.ToString(), HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = d >= m.First && d <= now, Background = Brush(0x122f49 + (int)(k / peak * 110) * 256 + (int)(k / peak * 145)), Foreground = Brush(0xffffff), BorderBrush = Brush(date == selected ? 0x77ffe5 : 0x34485a) };
                b.Click += (s, e) => { selected = date; More(); }; ToolTipService.SetToolTip(b, L($"{k:N3} кВт·ч")); Grid.SetRow(b, 1 + index / 7); Grid.SetColumn(b, index % 7); cal.Children.Add(b);
            }
            more.Children.Add(cal);
            var daily = m.Sum(selected, selected.AddDays(1)); Entry(selected.ToString("dd.MM.yyyy"), L($"{daily[0]:N3} кВт·ч"), m.Cash(daily[1]));
            var grid = new Grid { Height = 110, ColumnSpacing = 3 };
            var hours = Enumerable.Range(0, 24).Select(h => data.TryGetValue("H" + selected.AddHours(h).ToString("yyyyMMddHH"), out var v) ? v[0] : 0).ToArray();
            Info(hours.Max() > 0 ? L("По часам • кВт·ч") : L("Почасовых замеров за этот день пока нет"));
            for (int h = 0; h < 24; h++) { grid.ColumnDefinitions.Add(new ColumnDefinition()); var bar = new Border { Height = Math.Max(2, 108 * hours[h] / Math.Max(.000001, hours.Max())), Background = Brush(hours[h] > 0 ? 0x39aff5 : 0x78899a), VerticalAlignment = VerticalAlignment.Bottom }; Grid.SetColumn(bar, h); ToolTipService.SetToolTip(bar, L($"{h:00}:00   {hours[h]:F4} кВт·ч")); grid.Children.Add(bar); }
            more.Children.Add(grid); more.Children.Add(Row(-1, Enumerable.Range(0, 6).Select(x => Label($"{x * 4:00}:00", 12)).ToArray()));
            Info(L("Текущий период к предыдущему полному • кВт·ч"));
            foreach (int j in new[] { 0, 1, 2 })
            {
                DateTime a = j == 0 ? now : j == 1 ? now.AddDays(-((int)now.DayOfWeek + 6) % 7) : new DateTime(now.Year, now.Month, 1);
                DateTime p = j == 2 ? a.AddMonths(-1) : a.AddDays(j == 0 ? -1 : -7);
                double v = m.Sum(a, now.AddDays(1))[0], u = m.Sum(p, a)[0]; Entry(new[] { L("День"), L("Неделя"), L("Месяц") }[j], $"{v:N3} / {u:N3}", p < m.First || u == 0 ? L("Нет базы") : (v / u - 1).ToString("+0.0%;-0.0%;0%"));
            }
            Info(L("Топ дней по расходу")); foreach (var x in m.days.OrderByDescending(x => x.Value[0]).Take(5)) Entry(x.Key.ToString("dd.MM.yyyy"), L($"{x.Value[0]:N3} кВт·ч"), m.Cash(x.Value[1]));
        }
        DispatcherTimer tween;
        Storyboard pulse;
        void StopMotion() { tween?.Stop(); pulse?.Stop(); }
        void Smooth(Microsoft.UI.Xaml.Media.PointCollection pts)
        {
            tween?.Stop(); var old = line.Points;
            if (!VisibleNow || page != 0 || old == null || old.Count < 2 || pts.Count < 2) { line.Points = pts; return; }
            int step = 0; tween = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(24) };
            tween.Tick += (s, e) =>
            {
                double f = 1 - Math.Pow(1 - ++step / 14d, 3); var path = new Microsoft.UI.Xaml.Media.PointCollection();
                for (int i = 0; i < pts.Count; i++) { var a = old[Math.Min(i, old.Count - 1)]; var b = pts[i]; path.Add(new Windows.Foundation.Point(a.X + (b.X - a.X) * f, a.Y + (b.Y - a.Y) * f)); }
                line.Points = path; if (step >= 14) tween.Stop();
            }; tween.Start();
        }
        void Live()
        {
            thermal.Text = L($"CPU   {m.tempCpu}     •     GPU   {m.tempGpu}     •     Экранов   {m.displayCount}") + (m.opt.Plug == "" ? "" : m.Real ? "  ·  Shelly ✓" : "  ·  Shelly " + L("Нет связи"));
            if (page >= 3 && page < 7 && AppWindow.IsVisible && (page != 4 || m.tick % 5 == 1)) More();
            if (VisibleNow && page == 0)
            {
                var anim = new DoubleAnimation { From = .62, To = 1, Duration = TimeSpan.FromMilliseconds(450) };
                Storyboard.SetTarget(anim, power); Storyboard.SetTargetProperty(anim, "Opacity"); pulse?.Stop(); pulse = new Storyboard { Children = { anim } }; pulse.Begin();
            }
        }
    }
}
