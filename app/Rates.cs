using System;
using System.Collections.Generic;
partial class MeterEngine
{
    static string[] codes = { "UAH", "BYN", "RUB", "KZT", "USD", "EUR", "PLN", "GBP", "CZK", "CAD", "CHF", "TRY" };
    static string[] signs = { "₴", "Br", "₽", "₸", "$", "€", "zł", "£", "Kč", "CA$", "CHF", "₺" };
    static string[] titles => new[] { L("Гривна"), L("Белорусский рубль"), L("Российский рубль"), L("Тенге"), L("Доллар США"), L("Евро"), L("Польский злотый"), L("Фунт стерлингов"), L("Чешская крона"), L("Канадский доллар"), L("Швейцарский франк"), L("Турецкая лира") };
    int currency;
    static bool TryPrice(string text, out double value) =>
        double.TryParse(text.Trim().Replace(',','.'), System.Globalization.NumberStyles.AllowDecimalPoint,
            ci, out value) && value >= 0 && value <= 100000;
    string PriceText => price.ToString("0.##################");
    string Cash(double amount) => amount.ToString("#,##0.00##") + " " + signs[currency];

    // In older profiles every stored expense was in UAH, regardless of display currency.
    void InitTariff()
    {
        currency = extra.DirectTariff ? billing : 0;
        extra.DirectTariff = true;
        extra.Expenses ??= new();
        ChangeCurrency(billing);
        rate = price;
    }

    void ChangeCurrency(int next)
    {
        if (next == currency) return;
        Record();
        var previous = new Dictionary<string,double> { ["total"] = money };
        extra.Expenses.Remove(codes[next], out var incoming);
        double Swap(string key, double value)
        {
            if (value != 0) previous[key] = value;
            return incoming?.GetValueOrDefault(key) ?? 0;
        }
        foreach (var pair in days)
            pair.Value[1] = Swap(pair.Key.ToString("yyyyMMdd", ci), pair.Value[1]);
        foreach (var pair in extra.Data)
            pair.Value[1] = Swap(pair.Key, pair.Value[1]);
        extra.Expenses[codes[currency]] = previous;
        money = incoming?.GetValueOrDefault("total") ?? 0;
        cost = days[Current][1];
        billing = currency = next;
    }

    void ApplyTariff(int next, double value)
    {
        if (next < 0 || next >= codes.Length || !double.IsFinite(value) || value < 0 || value > 100000) return;
        if (currency == next && price == value) return;
        Accumulate();
        ChangeCurrency(next);
        rate = price = value;
        SaveData();
    }
}