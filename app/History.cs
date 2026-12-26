using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
partial class MeterEngine
{
    SortedDictionary<DateTime, double[]> days = new();
    int billing;
    double price = 4.32;
    DateTime First => DateTime.ParseExact(since, "dd.MM.yyyy", ci);
    DateTime Current => DateTime.ParseExact(day, "yyyyMMdd", ci);
    void ReadLedger(string[] a)
    {
        RestoreTime(a); days = new(); price = rate; billing = 0;
        if (a.Length >= 20)
        {
            billing = Math.Max(0, Array.IndexOf(codes, a[17])); price = double.Parse(a[18], ci);
            days = JsonSerializer.Deserialize<SortedDictionary<DateTime, double[]>>(a[19]);
        }
        else if (Current == First.AddDays(1)) days[First] = new[] { Math.Max(0, all - today), Math.Max(0, money - cost) };
        Record();
    }
    void Record() => days[Current] = new[] { today, cost };
    void WriteLedger(List<string> lines) { Record(); lines.Add(codes[billing]); lines.Add(price.ToString("R", ci)); lines.Add(JsonSerializer.Serialize(days)); lines.Add(JsonSerializer.Serialize(uptime)); lines.Add(measured.ToString("O", ci)); }
    void Bill() { if (Valid(billing)) rate = price * fx[billing]; }
    double[] Sum(DateTime start, DateTime end)
    {
        double k = 0, v = 0; foreach (var d in days) { if (d.Key >= end) break; if (d.Key >= start) { k += d.Value[0]; v += d.Value[1]; } }
        return new[] { k, v };
    }
    partial class Dashboard
    {
        ComboBox bill = new() { Width = 92 };
        StackPanel stats = new() { Spacing = 14 };
        ComboBox period = new() { Width = 155 }, metric = new() { Width = 145 };
        TextBlock forecast = Label("", 26), basis = Label("", 13, .8), month = Label("", 22), monthK = Label(""), estimate = Label(""), range = Label("", 15), avg = Label("", 14, .8);
        Grid plot = new() { ColumnSpacing = 4 };
        Button back = new() { Content = Glyph("\uE76B", 0x81cfff) }, next = new() { Content = Glyph("\uE76C", 0x81cfff) };
        int offset;
        void BuildStats()
        {
            foreach (string name in new[] { L("По дням"), L("По неделям"), L("По месяцам") }) period.Items.Add(name);
            metric.Items.Add(L("кВт·ч")); metric.Items.Add(L("Расходы")); metric.Items.Add(L("Время работы")); metric.Items.Add(L("кВт·ч за час")); period.SelectedIndex = metric.SelectedIndex = 0;
            period.SelectionChanged += (s, e) => { offset = 0; DrawStats(); }; metric.SelectionChanged += (s, e) => DrawStats();
            back.Click += (s, e) => { offset++; DrawStats(); }; next.Click += (s, e) => { offset = Math.Max(0, offset - 1); DrawStats(); };
            var hero = Card(new StackPanel { Spacing = 5, Children = { Row(1, Glyph("\uE9D9", 0x7be5ff), Label(L("Прогноз на месяц"), 16)), forecast, estimate, basis } }, 20);
            hero.RequestedTheme = ElementTheme.Dark; hero.Background = Brush(0x183953); basis.TextWrapping = TextWrapping.Wrap; estimate.Foreground = Brush(0x7fe4ff);
            TimePanel(); stats.Children.Add(hero);
            stats.Children.Add(Card(Row(0, new StackPanel { Spacing = 4, Children = { Label(L("С начала месяца"), 14, .8), month, monthK } }, avg)));
            stats.Children.Add(Card(new StackPanel { Spacing = 16, Children = { Row(2, period, metric, new Grid(), back, next), range, plot } }, 16));
            var note = Label(L("Учтены ПК и мониторы. Время сна исключено. Неделя начинается в понедельник. Прочерк означает, что данных нет."), 13, .72); note.TextWrapping = TextWrapping.Wrap; stats.Children.Add(note);
        }
        void DrawStats()
        {
            if (nav.SelectedItem != nav.MenuItems[1]) return;
            m.Record(); var now = m.Current; var first = new DateTime(now.Year, now.Month, 1);
            Times(now, first); var sum = m.Sum(first, now.AddDays(1)); month.Text = m.Cash(sum[1]); monthK.Text = L($"{sum[0]:N3} кВт·ч");
            var start = m.First > now.AddDays(-30) ? m.First : now.AddDays(-30);
            int count = Math.Max(0, (now - start).Days);
            double mean = count > 0 ? m.Sum(start, now)[0] / count : m.today / Math.Max(1.0 / 24, DateTime.Now.TimeOfDay.TotalDays);
            int length = DateTime.DaysInMonth(now.Year, now.Month);
            double projected = mean * length;
            forecast.Text = "≈ " + m.Cash(projected * m.rate);
            estimate.Text = L($"{projected:N1} кВт·ч  ·  {length} дн. по текущему тарифу");
            basis.Text = count == 0 ? L("Предварительно по неполному дню") : count == 1 ? L("По расходу за вчера  ·  пока мало данных") : L($"По среднему расходу за {count} дн.") + (count < 7 ? L("  ·  пока мало данных") : "");
            avg.Text = L($"В среднем за день\n{mean:N2} кВт·ч");
            int mode = period.SelectedIndex; int unit = metric.SelectedIndex;
            DateTime Step(int n) => mode == 0 ? now.AddDays(n) : mode == 1 ? now.AddDays(-((int)now.DayOfWeek + 6) % 7 + 7 * n) : first.AddMonths(n);
            int n = mode == 2 ? 6 : 7, lo = 1 - n - offset * n;
            var left = Step(lo); var right = Step(lo + n).AddDays(-1); if (right > now) right = now;
            range.Text = $"{left:dd.MM.yyyy}   —   {right:dd.MM.yyyy}   ·   " + new[] { L("кВт·ч"), codes[m.currency], L("ч:мин"), L("кВт·ч за час") }[unit];
            next.IsEnabled = offset > 0; back.IsEnabled = left > m.First;
            var values = Enumerable.Range(lo, n).Select(i => m.Sum(Step(i), Step(i + 1))).ToArray();
            double H(int j) => m.Hours(Step(lo + j), Step(lo + j + 1));
            double Value(int j) => unit switch { 1 => values[j][1] / m.fx[m.currency], 2 => H(j), 3 => H(j) > 0 ? values[j][0] / H(j) : 0, _ => values[j][0] };
            double peak = Math.Max(.000001, Enumerable.Range(0, n).Max(Value));
            plot.Children.Clear(); plot.ColumnDefinitions.Clear();
            for (int j = 0; j < n; j++)
            {
                var a = Step(lo + j); var b = Step(lo + j + 1); bool known = b > m.First; double v = Value(j);
                var col = new StackPanel { Spacing = 7 }; var track = new Grid { Height = 130, Width = 32, Background = Brush(0x383838), CornerRadius = new CornerRadius(5) };
                if (v > 0) track.Children.Add(new Border { Background = Brush(b > now ? 0x69e5cb : 0x5fbfff), Height = Math.Max(3, 130 * v / peak), VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(4) });
                var label = Label(known ? unit == 2 ? $"{(int)v}:{(int)(v * 60) % 60:00}" : v.ToString(v >= 100 ? "0.#" : "0.##") : "—", 13); label.HorizontalAlignment = HorizontalAlignment.Center;
                var caption = Label(a.ToString(mode == 2 ? "MM.yy" : "dd.MM"), 12, .8); caption.HorizontalAlignment = HorizontalAlignment.Center;
                col.Children.Add(label); col.Children.Add(track); col.Children.Add(caption);
                if (known) ToolTipService.SetToolTip(col, L($"{a:dd.MM.yy} — {(b > now ? now : b.AddDays(-1)):dd.MM.yy}\n{values[j][0]:N4} кВт·ч  ·  {m.Cash(values[j][1])}\n{Clock(H(j))}"));
                plot.ColumnDefinitions.Add(new ColumnDefinition()); Grid.SetColumn(col, j); plot.Children.Add(col);
            }
        }
    }
}
