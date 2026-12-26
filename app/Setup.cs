using System;
using System.IO;
using System.Globalization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Windowing;
using Windows.Graphics;

partial class MeterEngine
{
    public bool NeedsSetup => opt.SetupPending;
    Window welcome;

    void ShowSetup()
    {
        if (welcome != null) { welcome.Activate(); return; }
        var win = welcome = new Window { Title = "WattDesk", SystemBackdrop = new Microsoft.UI.Xaml.Media.MicaBackdrop() };
        win.AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Watt.ico"));
        var area = DisplayArea.GetFromWindowId(win.AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
        double scale = SetupDpi(WinRT.Interop.WindowNative.GetWindowHandle(win)) / 96d;
        int w = Math.Min((int)(530 * scale), area.Width), h = Math.Min((int)(650 * scale), area.Height);
        win.AppWindow.MoveAndResize(new RectInt32(area.X + (area.Width-w)/2, area.Y + (area.Height-h)/2, w, h));
        var panel = new StackPanel { Spacing = 13, Padding = new Thickness(28,20,28,24) };
        win.Content = new ScrollViewer { Content = panel };
        var langs = new[] { "RU", "UK", "EN" };
        var lang = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        foreach (var name in new[] { "Русский", "Українська", "English" }) lang.Items.Add(name);
        lang.SelectedIndex = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch { "uk" => 1, "en" => 2, _ => 0 };
        string T(string ru,string uk,string en) => lang.SelectedIndex switch { 1 => uk, 2 => en, _ => ru };
        var heading = new TextBlock { FontSize = 25, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        var unit = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        for (int i=0; i<codes.Length; i++) unit.Items.Add(codes[i] + "   " + signs[i]);
        unit.SelectedIndex = billing;
        var amount = new TextBox { Text = price.ToString("G", CultureInfo.CurrentCulture), MaxLength = 18 };
        var row = new Grid { ColumnSpacing = 12 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(156) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumn(amount,1); row.Children.Add(unit); row.Children.Add(amount);
        var sensors = new TextBlock { FontSize = 16, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
        var report = new TextBlock { TextWrapping = TextWrapping.Wrap, LineHeight = 23 };
        var retryButton = new Button();
        var checks = new StackPanel { Spacing = 8 };
        checks.Children.Add(sensors); checks.Children.Add(report); checks.Children.Add(retryButton);
        var info = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = .85 };
        var finish = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, Style = (Style)Application.Current.Resources["AccentButtonStyle"] };
        panel.Children.Add(heading); panel.Children.Add(lang); panel.Children.Add(row);
        panel.Children.Add(new Border { Child = checks, Padding = new Thickness(16), CornerRadius = new CornerRadius(8),
            Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(Windows.UI.Color.FromArgb(30,130,140,150)) });
        panel.Children.Add(info); panel.Children.Add(finish);
        bool writeError = false;
        bool Price(out double value) => double.TryParse(amount.Text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, ci, out value) && value >= 0 && value <= 100000;
        void Check()
        {
            string ok = T("готово","готово","ready"), missing = T("отсутствует","відсутній","missing");
            string driver;
            try {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO");
                driver = key == null ? missing : T("установлен","встановлено","installed");
            } catch { driver = T("нет доступа","немає доступу","access denied"); }
            bool Has(string name) => File.Exists(Path.Combine(AppContext.BaseDirectory,"Sensor",name));
            string estimate = T("оценка","оцінка","estimate");
            string Reading(double watts, bool fallback, string temp) =>
                watts < 0 ? T("проверка…","перевірка…","checking…") :
                (fallback ? estimate : $"{watts:0.#} W") + "   ·   " + (temp.Contains("°") ? temp : T("нет температуры","немає температури","temperature unavailable"));
            report.Text = $"PawnIO   ·   {driver}\nWattDesk.CpuSensor   ·   {(Has("WattDesk.CpuSensor.exe") ? ok : missing)}\nLibreHardwareMonitor   ·   {(Has("LibreHardwareMonitorLib.dll") ? ok : missing)}\nCPU   ·   {Reading(c,estC,tempCpu)}\nGPU   ·   {Reading(g,estG,tempGpu)}";
            finish.IsEnabled = Valid(unit.SelectedIndex) && Price(out _);
            info.Text = writeError ? T("Не удалось сохранить настройки.","Не вдалося зберегти налаштування.","Could not save settings.") :
                !Valid(unit.SelectedIndex) ? (fetching ? T("Загрузка курса…","Завантаження курсу…","Loading exchange rate…") :
                T("Нет курса. Проверьте интернет и повторите проверку или выберите UAH.","Немає курсу. Перевірте інтернет і повторіть перевірку або виберіть UAH.","Rate unavailable. Check your connection and retry or select UAH.")) :
                !Price(out _) ? T("Введите цену от 0 до 100 000.","Введіть ціну від 0 до 100 000.","Enter a price from 0 to 100,000.") :
                T("Без датчиков расход оценивается. Недостающие компоненты можно установить через установщик WattDesk.",
                  "Без датчиків витрати оцінюються. Відсутні компоненти можна встановити через інсталятор WattDesk.",
                  "Power is estimated when sensors are unavailable. Run WattDesk Setup to install missing components.");
        }
        void Translate()
        {
            heading.Text = T("Добро пожаловать в WattDesk","Вітаємо у WattDesk","Welcome to WattDesk");
            lang.Header = T("Язык интерфейса","Мова інтерфейсу","Interface language");
            unit.Header = T("Валюта","Валюта","Currency");
            amount.Header = T("Цена за кВт·ч","Ціна за кВт·год","Price per kWh") + " (" + codes[unit.SelectedIndex] + ")";
            sensors.Text = T("Проверка датчиков","Перевірка датчиків","Sensor check");
            retryButton.Content = T("Проверить ещё раз","Перевірити ще раз","Check again");
            finish.Content = T("Начать работу","Розпочати роботу","Get started");
            Check();
        }
        lang.SelectionChanged += (_,_) => Translate();
        unit.SelectionChanged += (_,_) => { amount.Text = unit.SelectedIndex == 0 ? 4.32.ToString() : ""; Translate(); };
        amount.TextChanged += (_,_) => Check();
        retryButton.Click += (_,_) => { retry = default; RefreshRates(); Poll(); Check(); };
        var refresh = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        refresh.Tick += (_,_) => Check();
        win.Closed += (_,_) => { refresh.Stop(); if (NeedsSetup) Quit(); };
        finish.Click += (_,_) =>
        {
            if (!Valid(unit.SelectedIndex) || !Price(out var value)) return;
            Accumulate();
            since = DateTime.Today.ToString("dd.MM.yyyy", ci);
            day = DateTime.Today.ToString("yyyyMMdd", ci);
            billing = currency = unit.SelectedIndex;
            price = value; Bill(); SaveData();
            if (!fail) { opt.Lang = langs[lang.SelectedIndex]; opt.SetupPending = false; Persist(); }
            if (fail) { opt.SetupPending = true; writeError = true; Check(); return; }
            language = opt.Lang;
            var items = ni.ContextMenuStrip.Items;
            int i = 0;
            foreach (var text in new[] { "Открыть WattDesk","Изменить тариф","Выход","Подключить датчик CPU" }) items[i++].Text = L(text);
            ni.Visible = true;
            Reveal();
            win.Close(); welcome = null;
        };
        Translate(); refresh.Start(); win.Activate();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint="GetDpiForWindow")]
    static extern uint SetupDpi(IntPtr hwnd);
}
