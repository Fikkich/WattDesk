using System;
using System.IO;
using System.Diagnostics.Eventing.Reader;
using System.Collections.Generic;
using System.Text.Json;
using System.Linq;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
partial class MeterEngine
{
    SortedDictionary<DateTime, double> uptime = new();
    DateTime measured;
    void AddTime(DateTime a, DateTime b)
    {
        while (a < b)
        {
            DateTime end = a.Date.AddDays(1); if (end > b) end = b;
            uptime[a.Date] = uptime.GetValueOrDefault(a.Date) + (end - a).TotalSeconds; a = end;
        }
    }
    void RestoreTime(string[] lines)
    {
        if (lines.Length > 21) { uptime = JsonSerializer.Deserialize<SortedDictionary<DateTime, double>>(lines[20]); measured = DateTime.Parse(lines[21], ci); }
        else measured = File.GetCreationTime(Path.Combine(dir, "usage.txt"));
    }
    void RecoverTime()
    {
        var now = DateTime.Now; if (measured.Date < First) measured = First; if (measured > now) measured = now;
        try
        {
            string utc = measured.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", ci);
            var q = new EventLogQuery("System", PathType.LogName, "*[System[TimeCreated[@SystemTime >= '" + utc + "'] and ((Provider[@Name='Microsoft-Windows-Kernel-General'] and (EventID=12 or EventID=13)) or (Provider[@Name='Microsoft-Windows-Kernel-Power'] and (EventID=42 or EventID=107 or EventID=506 or EventID=507)))]]");
            using var log = new EventLogReader(q);
            DateTime cursor = measured; bool active = true;
            while (true)
            {
                using var ev = log.ReadEvent(); if (ev == null) break;
                if (ev.TimeCreated is not DateTime t || t < cursor || t > now) continue;
                if (ev.Id == 13 || ev.Id == 42 || ev.Id == 506) { if (active) AddTime(cursor, t); active = false; cursor = t; }
                else if (!active || ev.Id == 12) { active = true; cursor = t; }
            }
            if (active) AddTime(cursor, now);
        }
        catch (Exception ex) { File.WriteAllText(file + ".time-error", ex.Message); }
        measured = now; QueryUnbiasedInterruptTime(out last);
    }
    void TickTime(double dt)
    {
        var end = DateTime.Now; if (dt > 0 && dt < 86400) AddTime(end.AddSeconds(-dt), end); measured = end;
    }
    double Hours(DateTime from, DateTime until) => uptime.Where(x => x.Key >= from && x.Key < until).Sum(x => x.Value) / 3600;
    partial class Dashboard
    {
        TextBlock[,] cells = new TextBlock[4, 4];
        static string Clock(double h) => L($"{(int)h} ч {(int)(h * 60) % 60:00} мин");
        void TimePanel()
        {
            var panel = new StackPanel { Spacing = 9 };
            panel.Children.Add(Row(1, Glyph("\uE823", 0x7bdcff), Label(L("Время работы ПК"), 17), Label(L("С ") + m.since, 13, .7)));
            panel.Children.Add(Row(-1, Label(L("Период"), 13, .7), Label(L("Включён"), 13, .7), Label(L("кВт·ч за час"), 13, .7), Label(L("Цена за час"), 13, .7)));
            for (int i = 0; i < 4; i++)
            {
                for (int j = 0; j < 4; j++) cells[i, j] = Label("", 14);
                cells[i, 1].Foreground = Brush(0x76dfff); cells[i, 0].Text = new[] { L("Сегодня"), L("Эта неделя"), L("Этот месяц"), L("Всё время") }[i];
                panel.Children.Add(Row(-1, cells[i, 0], cells[i, 1], cells[i, 2], cells[i, 3]));
            }
            stats.Children.Add(Card(panel));
        }
        void Times(DateTime now, DateTime first)
        {
            var dates = new[] { now, now.AddDays(-((int)now.DayOfWeek + 6) % 7), first, m.First };
            for (int i = 0; i < 4; i++)
            {
                double h = m.Hours(dates[i], now.AddDays(1)); var data = m.Sum(dates[i], now.AddDays(1));
                cells[i, 1].Text = Clock(h); cells[i, 2].Text = h > 0 ? $"{data[0] / h:N3}" : "—"; cells[i, 3].Text = h > 0 ? m.Cash(data[1] / h) : "—";
            }
        }
    }
}
