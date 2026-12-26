using System;
using System.IO;
using System.Text.Json;
using System.Collections.Generic;
using System.Net.Http;
partial class MeterEngine
{
    static string[] codes = { "UAH", "BYN", "RUB", "KZT", "USD", "EUR", "PLN", "GBP", "CZK", "CAD", "CHF", "TRY" };
    static string[] signs = { "₴", "Br", "₽", "₸", "$", "€", "zł", "£", "Kč", "CA$", "CHF", "₺" };
    static string[] titles => new[] { L("Гривна"), L("Белорусский рубль"), L("Российский рубль"), L("Тенге"), L("Доллар США"), L("Евро"), L("Польский злотый"), L("Фунт стерлингов"), L("Чешская крона"), L("Канадский доллар"), L("Швейцарский франк"), L("Турецкая лира") };
    int currency;
    DateTime stamp;
    string cache = Path.Combine(dir, "nbu.json");
    double[] fx = new double[codes.Length];
    DateTime other;
    string cross = Path.Combine(dir, "cross.json");
    bool Valid(int i) => i >= 0 && i < fx.Length && fx[i] > 0;
    bool ParseCross(string json)
    {
        using var doc = JsonDocument.Parse(json); var root = doc.RootElement;
        if (root.GetProperty("base_code").GetString() != "UAH") return false;
        var d = DateTimeOffset.FromUnixTimeSeconds(root.GetProperty("time_last_update_unix").GetInt64()).UtcDateTime.Date;
        if (d < other || d > DateTime.Today) return false;
        var r = root.GetProperty("rates"); double by = 1 / r.GetProperty("BYN").GetDouble(), ru = 1 / r.GetProperty("RUB").GetDouble();
        if (!(by > 0 && ru > 0 && double.IsFinite(by + ru))) return false;
        fx[1] = by; fx[2] = ru; other = d; return true;
    }
    bool fetching;
    DateTime retry;
    bool ParseRates(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var rates = (double[])fx.Clone(); rates[0] = 1; DateTime date = default;
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            int i = Array.IndexOf(codes, r.GetProperty("cc").GetString()); if (i <= 2) continue;
            rates[i] = r.GetProperty("rate").GetDouble();
            date = DateTime.ParseExact(r.GetProperty("exchangedate").GetString(), "dd.MM.yyyy", ci);
        }
        for (int j = 3; j < rates.Length; j++) if (rates[j] <= 0 || !double.IsFinite(rates[j])) return false;
        if (date > DateTime.Today || date < stamp) return false;
        fx = rates; stamp = date; return true;
    }
    void InitRates()
    {
        fx[0] = 1; try { ParseCross(File.ReadAllText(cross)); } catch { }
        try { ParseRates(File.ReadAllText(cache)); } catch { }
        if (!Valid(currency)) currency = 0;
    }
    async void RefreshRates()
    {
        bool needCross = other != DateTime.Today;
        if (fetching || (!needCross && stamp == DateTime.Today) || DateTime.Now < retry || preview) return;
        fetching = true; retry = DateTime.Now.AddMinutes(30);
        try
        {
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
            if (needCross) try
                {
                    var extra = await client.GetStringAsync("https://open.er-api.com/v6/latest/UAH");
                    if (ParseCross(extra)) { Accumulate(); Bill(); File.WriteAllText(cross + ".tmp", extra); File.Move(cross + ".tmp", cross, true); }
                }
                catch { }
            if (stamp == DateTime.Today) return;
            var json = await client.GetStringAsync("https://bank.gov.ua/NBUStatService/v1/statdirectory/exchange?date=" + DateTime.Today.ToString("yyyyMMdd", ci) + "&json");
            if (ParseRates(json)) { Accumulate(); Bill(); File.WriteAllText(cache + ".tmp", json); File.Move(cache + ".tmp", cache, true); }
        }
        catch { }
        finally { fetching = false; }
    }
    string Cash(double hryvnia) => (hryvnia / fx[currency]).ToString(currency == 0 ? "N3" : "N4") + " " + signs[currency];
}
