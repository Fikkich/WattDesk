using System.Linq;
using System;
using System.IO;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Windowing;
using Windows.Graphics;
namespace Desk
{
    public partial class NativeApp : Application
    {
        string mode;
        MeterEngine engine;
        public NativeApp(string mode)
        {
            this.mode = mode;
            UnhandledException += (o, e) => File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WattDesk", "ui-error.txt"), e.Exception.ToString());
            InitializeComponent();

        }
        protected override void OnLaunched(LaunchActivatedEventArgs e) { try { engine = new MeterEngine(); if (engine.NeedsSetup || (mode != "--tray" && mode != "--demo")) engine.Open(); } catch (Exception ex) { File.WriteAllText(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WattDesk", "ui-error.txt"), ex.ToString()); Environment.Exit(3); } }
    }
}
partial class MeterEngine
{
    public void Open() => Reveal();
    partial class Dashboard : Window
    {
        MeterEngine m;
        NavigationView nav = new() { PaneDisplayMode = NavigationViewPaneDisplayMode.Left, OpenPaneLength = 225, IsBackButtonVisible = NavigationViewBackButtonVisible.Collapsed, IsSettingsVisible = false, IsPaneToggleButtonVisible = false };
        StackPanel home = new() { Spacing = 10 }, settings = new() { Spacing = 6 };
        ScrollViewer scroll = new() { Padding = new Thickness(24, 8, 24, 24) };
        TextBlock power = Label("", 34), hour = Label("", 16), pc = Label(""), status = Label("", 13);
        TextBlock gpuTitle, screenTitle;
        TextBlock[] watts = new TextBlock[8], sums = new TextBlock[2], energy = new TextBlock[2];
        ProgressBar[] bars = new ProgressBar[8];
        NumberBox[] fields = new NumberBox[5];
        Microsoft.UI.Xaml.Shapes.Polyline line = new() { Stroke = Brush(0x65d4ff), StrokeThickness = 2, Height = 56, Width = 160 };
        static SolidColorBrush Brush(int v) => new(Windows.UI.Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v));
        static TextBlock Label(string text, int size = 14, double opacity = 1) => new() { Text = text, FontSize = size, Opacity = opacity, VerticalAlignment = VerticalAlignment.Center, FontWeight = size >= 20 ? Microsoft.UI.Text.FontWeights.SemiBold : Microsoft.UI.Text.FontWeights.Normal };
        static Border Card(UIElement child, int pad = 16) => new() { Child = child, Padding = new Thickness(pad), CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Windows.UI.Color.FromArgb(32, 135, 145, 156)), BorderBrush = new SolidColorBrush(Windows.UI.Color.FromArgb(40, 135, 145, 156)), BorderThickness = new Thickness(1) };
        static Grid Row(double split, params FrameworkElement[] kids)
        {
            var grid = new Grid { ColumnSpacing = 12 };
            for (int i = 0; i < kids.Length; i++) { grid.ColumnDefinitions.Add(new ColumnDefinition { Width = i == split || split < 0 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto }); Grid.SetColumn(kids[i], i); grid.Children.Add(kids[i]); }
            return grid;
        }
        static FontIcon Glyph(string s, int color) => new() { Glyph = s, FontSize = 18, Foreground = Brush(color) };
        string[] names = { L("Процессор"), L("Видеокарта"), L("Материнская плата"), L("Оперативная память"), L("Накопители"), L("Вентиляторы"), L("Потери блока питания"), L("Мониторы") };
        ComboBox choose = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
        static Image Svg(string name, int size) => new() { Source = new Microsoft.UI.Xaml.Media.Imaging.SvgImageSource(new Uri(Path.Combine(AppContext.BaseDirectory, name + ".svg"))) { RasterizePixelWidth = size * 3 }, Width = size, Height = size };
        public Dashboard(MeterEngine engine)
        {
            m = engine; Title = "WattDesk"; AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Watt.ico")); SystemBackdrop = new MicaBackdrop();
            AppWindow.TitleBar.PreferredTheme = TitleBarTheme.Dark;
            var area = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            double scale = GetDpiForWindow(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96d;
            int w = Math.Min((int)(975 * scale), area.Width), h = Math.Min((int)(830 * scale), area.Height);
            AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width - w) / 2, area.Y + (area.Height - h) / 2, w, h));
            AppWindow.Closing += (s, e) => { if (!m.quitting) { e.Cancel = true; StopMotion(); AppWindow.Hide(); } };
            nav.MenuItems.Add(new NavigationViewItem { Content = L("Обзор"), Icon = Glyph("\uE80F", 0xffb079) });
            nav.MenuItems.Add(new NavigationViewItem { Content = L("Статистика"), Icon = Glyph("\uE9D9", 0x65e4b8) });
            nav.MenuItems.Add(new NavigationViewItem { Content = L("Настройки"), Icon = Glyph("\uE713", 0x65caff) });

            var brand = Row(1, Svg("Watt", 34), Label("WattDesk", 21)); brand.Margin = new Thickness(15, 22, 0, 24); nav.PaneHeader = brand;
            var footer = new StackPanel { Spacing = 8, Margin = new Thickness(15, 0, 15, 20) };
            footer.Children.Add(Row(1, Glyph("\uE8C7", 0x7adcff), Label(L("Цена за 1 кВт·ч"))));
            var quickPrice = new TextBox { Text = m.PriceText, MaxLength = 18 };
            var settingPrice = new TextBox { Text = quickPrice.Text, MaxLength = 18, Width = 120 };
            footer.Children.Add(quickPrice);
            footer.Children.Add(choose);
            nav.PaneFooter = footer;
            for (int i = 0; i < codes.Length; i++) choose.Items.Add(codes[i] + "   " + signs[i]);
            choose.SelectedIndex = m.currency;
            nav.Content = scroll;
            nav.SelectionChanged += (s, e) =>
            {
                page = s.MenuItems.IndexOf(s.SelectedItem); Memory(); if (page != 0) StopMotion(); if (page == 7) { nav.Header = L("Управление"); Center(); scroll.Content = center; scroll.ChangeView(null, 0, null); return; }
                if (page >= 3) { nav.Header = ((NavigationViewItem)s.SelectedItem).Content; scroll.Content = more; More(); scroll.ChangeView(null, 0, null); return; }
                bool edit = s.SelectedItem == nav.MenuItems[2], chart = s.SelectedItem == nav.MenuItems[1]; nav.Header = edit ? L("Настройки") : chart ? L("Статистика") : L("Энергопотребление");
                if (edit) { bill.SelectedIndex = m.billing; for (int i = 0; i < 5; i++) fields[i].Value = m.cfg[i]; }
                scroll.Content = edit ? settings : chart ? stats : home; scroll.ChangeView(null, 0, null); if (chart) { offset = 0; DrawStats(); }
            };
            nav.PaneOpened += (o, e) => footer.Visibility = Visibility.Visible; nav.PaneClosed += (o, e) => footer.Visibility = Visibility.Collapsed; nav.SizeChanged += (s, e) => { var mode = e.NewSize.Width < 800 ? NavigationViewPaneDisplayMode.LeftCompact : NavigationViewPaneDisplayMode.Left; if (nav.PaneDisplayMode != mode) { nav.PaneDisplayMode = mode; nav.IsPaneOpen = e.NewSize.Width >= 800; nav.IsPaneToggleButtonVisible = !nav.IsPaneOpen; brand.Visibility = nav.IsPaneOpen ? Visibility.Visible : Visibility.Collapsed; } };
            var hero = Card(Row(0, new StackPanel { Spacing = 3, Children = { Row(1, Glyph("\uE945", 0x85eeff), Label(L("Из розетки  ·  ПК и мониторы"), 14, .94)), power, hour } }, new StackPanel { Spacing = 10, VerticalAlignment = VerticalAlignment.Center, Children = { Row(1, Glyph("\uE977", 0x8ecfff), pc), line } }), 20);
            hero.RequestedTheme = ElementTheme.Dark; hero.Background = new LinearGradientBrush { StartPoint = new Windows.Foundation.Point(0, 0), EndPoint = new Windows.Foundation.Point(1, 1), GradientStops = { new GradientStop { Color = Brush(0x114463).Color, Offset = 0 }, new GradientStop { Color = Brush(0x202c48).Color, Offset = 1 } } }; hour.Foreground = Brush(0x77dbff); home.Children.Add(hero);
            var list = new StackPanel { Spacing = 1 };
            string[] icons = { "\uE950", "\uE7F4", "\uE964", "\uE7F8", "\uEDA2", "\uE9CA", "\uE945", "\uE7F4" };
            int[] colors = { 0x60cdff, 0x98da64, 0xc4a2ff, 0x4cdac4, 0xb7c8de, 0x67caff, 0xffbe58, 0x71d1ff };
            for (int i = 0; i < 8; i++)
            {
                var title = Label(names[i]); if (i == 1) gpuTitle = title; if (i == 7) screenTitle = title; title.Width = 168;
                bars[i] = new ProgressBar { Maximum = 1, VerticalAlignment = VerticalAlignment.Center, Foreground = Brush(colors[i]) };
                watts[i] = new TextBlock { Width = 95, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
                var row = Row(2, Svg("i" + i, 21), title, bars[i], watts[i]); row.Height = 36; list.Children.Add(row);
            }
            var breakdown = Card(list, 12);
            Border[] cards = new Border[2];
            for (int i = 0; i < 2; i++)
            {
                sums[i] = Label("", 23); energy[i] = Label(""); energy[i].Foreground = Brush(0x77dbff);
                cards[i] = Card(new StackPanel { Spacing = 4, Children = { Row(1, Glyph(i == 0 ? "\uE787" : "\uE81C", i == 0 ? 0x5ee6b9 : 0xb1a0ff), Label(i == 0 ? L("Сегодня") : L("Всего с ") + m.since, 14, .88)), sums[i], energy[i] } });
            }
            home.Children.Add(Row(-1, cards)); home.Children.Add(breakdown); status.Opacity = .8; status.TextWrapping = TextWrapping.Wrap; home.Children.Add(status);
            BuildStats(); foreach (var code in codes) bill.Items.Add(code); bill.SelectedIndex = m.billing;
            string[] hints = { L("Без процессора и других компонентов"), L("Суммарная мощность памяти"), L("Все накопители вместе"), L("Суммарная мощность вентиляторов"), L("Эффективность преобразования энергии"), L("Цена за 1 кВт·ч") };
            for (int i = 0; i < 6; i++)
            {
                if (i < 5) fields[i] = new NumberBox { Minimum = i == 4 ? 1 : 0, Maximum = i == 4 ? 100 : 999, SmallChange = 1, SpinButtonPlacementMode = NumberBoxSpinButtonPlacementMode.Compact, Width = 120 };
                var unit = Label(i == 4 ? "%" : L("Вт")); unit.Width = 30;
                settings.Children.Add(Card(Row(1, i == 5 ? (FrameworkElement)Glyph("\uE8C7", 0x82dcff) : Svg("i" + (i + 2), 22), new StackPanel { Children = { Label(i < 4 ? names[i + 2] : i == 4 ? L("КПД блока питания") : L("Тариф"), 16), Label(hints[i], 13, .7) } }, i == 5 ? (FrameworkElement)settingPrice : fields[i], i == 5 ? (FrameworkElement)bill : unit)));
            }
            var save = new Button { Content = Row(1, Glyph("\uE74E", 0x102030), Label(L("Сохранить"))), Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
            var note = Label(L("Тариф сохраняется автоматически. Расходы ведутся отдельно для каждой валюты."), 13, .8);
            var delay = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            TextBox pending = null;
            void Apply(TextBox box, ComboBox selector)
            {
                delay.Stop();
                pending = null;
                if (!TryPrice(box.Text, out double value))
                {
                    value = m.price;
                    box.Text = m.PriceText;
                }
                m.ApplyTariff(selector.SelectedIndex, value);
                if (bill.SelectedIndex != m.currency) bill.SelectedIndex = m.currency;
                if (choose.SelectedIndex != m.currency) choose.SelectedIndex = m.currency;
                var other = box == quickPrice ? settingPrice : quickPrice;
                if (other.Text != box.Text) other.Text = box.Text;
                Update();
                if (page == 1) DrawStats();
                if (page >= 3 && page <= 6) More();
            }
            FlushPrice = () => { if (pending != null) Apply(pending, pending == quickPrice ? choose : bill); };
            delay.Tick += (_,_) => FlushPrice();
            void Bind(TextBox box, ComboBox selector)
            {
                box.TextChanged += (_,_) => { if (box.Text != (box == quickPrice ? settingPrice : quickPrice).Text) { delay.Stop(); pending = box; delay.Start(); } };
                box.LostFocus += (_,_) => { Apply(box, selector); box.Text = m.PriceText; };
                selector.SelectionChanged += (_,_) => { if (selector.SelectedIndex >= 0 && selector.SelectedIndex != m.currency) Apply(pending ?? box,selector); };
            }
            Bind(quickPrice,choose);
            Bind(settingPrice,bill);
            note.TextWrapping = TextWrapping.Wrap;
            void Commit() { foreach (var f in fields) if (!double.IsFinite(f.Value)) { note.Text = L("Заполните все поля."); return; } m.Accumulate(); for (int i = 0; i < 5; i++) m.cfg[i] = fields[i].Value; m.prev = m.Wall(); m.SaveData(); Update(); nav.SelectedItem = nav.MenuItems[0]; }
            save.Click += (s, e) => Commit(); testCommit = Commit;
            settings.Children.Add(Row(0, note, save));
            AppWindow.Changed += (_, _) => { if (!VisibleNow) StopMotion(); }; Setup(); tiles = System.Linq.Enumerable.ToArray(home.Children); Arrange(); Content = nav; nav.SelectedItem = nav.MenuItems[0]; Update();
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        public void Settings() => nav.SelectedItem = nav.MenuItems[2];
        public bool VisibleNow => AppWindow.IsVisible && !(AppWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Minimized);
        public void ShowWindow()
        {
            if (!preview && !clean && Environment.GetCommandLineArgs().ElementAtOrDefault(1) == "--updated" && !shownNotice)
            {
                shownNotice = true;
                var notice = new InfoBar { Severity = InfoBarSeverity.Success, Title = "WattDesk " + VersionText, Message = L("Обновление установлено. История сохранена."), IsOpen = true };
                home.Children.Insert(0, notice);
            }
            AppWindow.Show(); if (AppWindow.Presenter is OverlappedPresenter p && p.State == OverlappedPresenterState.Minimized) p.Restore(); Activate(); Update();
            if (preview) Check();
        }
        bool shownNotice;
        public System.Action FlushPrice;
        System.Action testCommit;
        static async System.Threading.Tasks.Task Capture(UIElement view, string fileName)
        {
            var bmp = new Microsoft.UI.Xaml.Media.Imaging.RenderTargetBitmap(); await bmp.RenderAsync(view);
            var pixels = await bmp.GetPixelsAsync();
            using (var stream = new Windows.Storage.Streams.InMemoryRandomAccessStream())
            {
                var enc = await Windows.Graphics.Imaging.BitmapEncoder.CreateAsync(Windows.Graphics.Imaging.BitmapEncoder.PngEncoderId, stream);
                enc.SetPixelData(Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Ignore, (uint)bmp.PixelWidth, (uint)bmp.PixelHeight, 96, 96, System.Runtime.InteropServices.WindowsRuntime.WindowsRuntimeBufferExtensions.ToArray(pixels)); await enc.FlushAsync(); stream.Seek(0);
                using var dest = File.Create(Path.Combine(AppContext.BaseDirectory, fileName)); await stream.AsStreamForRead().CopyToAsync(dest);
            }
        }
        async void Check()
        {
            var original = m.money;
            choose.SelectedIndex = 2;
            await System.Threading.Tasks.Task.Delay(150);
            if (m.rate != 4.32 || m.currency != 2 || m.money != 0) throw new InvalidDataException("Currency switch");
            bill.SelectedIndex = 0;
            await System.Threading.Tasks.Task.Delay(150);
            if (m.money != original || m.currency != 0) throw new InvalidDataException("Currency restore");
            foreach (var item in new[] { 0, 1, 2, 3, 4, 5, 6, 7 })
            {
                nav.SelectedItem = nav.MenuItems[item];
                await System.Threading.Tasks.Task.Delay(900);
                await Capture(nav, "page" + item + ".png");
            }
            var testWindow = new UpdateWindow(2, "2.3.4", L("Проверка интерфейса обновлений"), 172000000);
            await System.Threading.Tasks.Task.Delay(400);
            testWindow.Report(92880000, 172000000);
            await System.Threading.Tasks.Task.Delay(500);
            await Capture(testWindow.Content, "page-update.png");
            testWindow.Finish();
            m.prev = -1; m.Quit();
        }
        string W(double v) => v < 0 ? "—" : v.ToString("0.0") + L(" Вт");
        public void Update()
        {
            Memory(); Live(); DrawStats();
            screenTitle.Text = names[7] + " × " + m.displayCount;
            int discrete = m.graphics.Count(x => !x.Integrated);
            gpuTitle.Text = discrete > 1 ? "GPU × " + discrete : discrete == 0 && m.graphics.Length > 0 ? "iGPU · CPU" : names[1];
            double total = m.prev < 0 ? -1 : m.prev + m.monitors;
            power.Text = total < 0 ? "—" : (m.Real ? "" : "≈ ") + W(total); pc.Text = L("Только ПК   ") + W(m.prev); hour.Text = total < 0 ? L("Ожидание датчиков") : m.Cash(total * m.rate / 1000) + L(" / ч");
            double[] vs = { m.c, m.g, m.cfg[0], m.cfg[1], m.cfg[2], m.cfg[3], m.Real ? -1 : m.prev * (1 - m.Efficiency / 100), m.monitors };
            for (int i = 0; i < 8; i++) { watts[i].Text = ((i > 1 || i == 0 && m.estC || i == 1 && m.estG) && vs[i] > 0 ? "≈ " : "") + W(vs[i]); if (i == 1 && discrete == 0 && m.graphics.Length > 0) watts[i].Text = "—"; bars[i].Value = total > 0 ? Math.Max(0, vs[i] / total) : 0; }
            for (int i = 0; i < 2; i++) { sums[i].Text = m.Cash(i == 0 ? m.cost : m.money); energy[i].Text = (i == 0 ? m.today : m.all).ToString("0.00000") + L(" кВт·ч"); }
            ToolTipService.SetToolTip(choose, titles[m.currency]);
            status.Text = m.fail ? L("Ошибка сохранения истории") : total < 0 ? L("Нет данных датчиков. Учёт приостановлен.") : (m.estC || m.estG ? L("Нет датчика ") + (m.estC ? "CPU " : "") + (m.estG ? "GPU " : "") + L("· проверьте оценки") : L("CPU и GPU — датчики")) + L("   ·   ≈ оценка   ·   КПД БП ") + m.Efficiency.ToString("0.#") + L(" %   ·   интервал ") + m.extra.Interval + L(" с");
            float max = 1; foreach (var v in m.hist) max = Math.Max(v, max); var pts = new PointCollection(); for (int i = 0; i < m.hist.Count; i++) pts.Add(new Windows.Foundation.Point(2 + 156.0 * i / Math.Max(1, m.hist.Count - 1), 54 - 50 * m.hist[i] / max)); Smooth(pts); line.Opacity = m.hist.Count > 1 ? 1 : 0;
        }
    }
}


