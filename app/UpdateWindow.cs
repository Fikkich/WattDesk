using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;

partial class MeterEngine
{
    sealed class UpdateWindow : Window
    {
        readonly TaskCompletionSource<bool> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        readonly ProgressBar progress = new() { Minimum = 0, Maximum = 100, Visibility = Visibility.Collapsed };
        readonly TextBlock state = new() { TextWrapping = TextWrapping.Wrap };
        readonly Button later = new() { Content = L("Обновить позже") };
        readonly Button install = new() { Content = L("Обновить сейчас") };
        bool locked;
        public Task<bool> Answer => answer.Task;

        public UpdateWindow(int theme, string version, string notes, long bytes)
        {
            Title = "WattDesk   •   " + version;
            AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Watt.ico"));
            SystemBackdrop = new MicaBackdrop();
            var root = new Grid { Padding = new Thickness(25), RowSpacing = 16, RequestedTheme = (ElementTheme)theme };
            void Add(FrameworkElement child, bool fill = false)
            {
                Grid.SetRow(child, root.RowDefinitions.Count);
                root.RowDefinitions.Add(new RowDefinition { Height = fill ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
                root.Children.Add(child);
            }
            Add(new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 12,
                Children = {
                new FontIcon { Glyph = "\uE895", FontSize = 24 },
                new TextBlock { Text = L("Доступно обновление"), FontSize = 23, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold }
            }
            });
            Add(new TextBlock { Text = $"WattDesk  {VersionText}   →   {version}      ·      {bytes / 1048576d:F1} MB" });
            var lines = notes.Replace("\r", "").Split('\n').Select(x => x.TrimStart('#', ' ').Replace("**", "").Replace("• ", "•  "));
            var changes = new TextBlock { Text = string.Join("\n", lines), TextWrapping = TextWrapping.Wrap, IsTextSelectionEnabled = true };
            Add(new Border
            {
                Padding = new Thickness(14),
                CornerRadius = new CornerRadius(10),
                Background = new SolidColorBrush(Windows.UI.Color.FromArgb(25, 140, 155, 175)),
                Child = new ScrollViewer { Content = changes }
            }, true);
            Add(progress);
            state.Text = L("Перед установкой будет создана резервная копия.");
            Add(state);
            install.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
            Add(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Right, Children = { later, install } });
            later.Click += (_, _) => Close();
            install.Click += (_, _) => { locked = true; later.IsEnabled = install.IsEnabled = false; answer.TrySetResult(true); };
            AppWindow.Closing += (_, e) => e.Cancel = locked;
            Closed += (_, _) => answer.TrySetResult(false);
            Content = root;
            var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Primary).WorkArea;
            double dpi = GetDpi(WinRT.Interop.WindowNative.GetWindowHandle(this)) / 96d;
            int w = Math.Min(work.Width, (int)(560 * dpi)), h = Math.Min(work.Height, (int)(510 * dpi));
            AppWindow.MoveAndResize(new RectInt32(work.X + (work.Width - w) / 2, work.Y + (work.Height - h) / 2, w, h));
            Activate();
        }
        [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetDpiForWindow")]
        static extern uint GetDpi(IntPtr window);
        public void Report(long done, long size)
        {
            later.Visibility = install.Visibility = Visibility.Collapsed;
            progress.Visibility = Visibility.Visible;
            progress.Value = done * 100d / size;
            state.Text = done == size ? L("Проверка SHA-256…") : $"{L("Загрузка")}   {progress.Value:F0}%     ·     {done / 1048576d:F1} / {size / 1048576d:F1} MB";
        }
        public void Finish() { locked = false; Close(); }
    }
    async void AfterUpdate()
    {
        string[] args = Environment.GetCommandLineArgs();
        if (args.Length != 3 || args[1] != "--updated" || preview || clean) return;
        ni.ShowBalloonTip(6000, "WattDesk " + VersionText, L("Обновление установлено. История сохранена."), System.Windows.Forms.ToolTipIcon.Info);
        try
        {
            string path = Path.GetFullPath(args[2]);
            if (!string.Equals(Path.GetDirectoryName(path), Path.TrimEndingDirectorySeparator(Path.GetTempPath()), StringComparison.OrdinalIgnoreCase)) return;
            var name = Path.GetFileNameWithoutExtension(path);
            if (!name.StartsWith("WattDesk-", StringComparison.Ordinal) || !Guid.TryParseExact(name.Substring(9), "D", out _) || Path.GetExtension(path) != ".exe") return;
            for (int attempt = 0; attempt < 20 && File.Exists(path); attempt++)
            {
                await Task.Delay(1500);
                try { File.Delete(path); return; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex.Message); }
    }
}
