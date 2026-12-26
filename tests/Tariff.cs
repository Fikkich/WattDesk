using System;
using System.Collections.Generic;
using System.Globalization;

partial class MeterEngine
{
    class TestProfile
    {
        public int ScreenWatts = 25;
        public double GpuFallback = 20;
        public bool DirectTariff;
        public Dictionary<string,Dictionary<string,double>> Expenses = new();
        public Dictionary<string,double[]> Data = new() { ["Agame"] = new[] { 1d, 4d } };
    }

    static readonly CultureInfo ci = CultureInfo.InvariantCulture;
    static string L(string text) => text;
    readonly Dictionary<DateTime,double[]> days = new();
    DateTime Current => DateTime.Today;
    int billing, writes;
    double money, cost, price, rate;
    void Record() => days[Current] = new[] { 1d, cost };
    void Accumulate() {}
    void SaveData() => writes++;

    void TestTariff()
    {
        if (!TryPrice("4,32",out var n) || n != 4.32 || !TryPrice("0.00001",out n) || n != .00001 ||
            TryPrice("-1",out _) || TryPrice("100001",out _) || TryPrice("NaN",out _) || TryPrice("",out _))
            throw new Exception("Price input");
        money = 30; cost = 4; currency = 2; billing = 4; price = .21;
        InitTariff();
        if (currency != 4 || rate != .21 || money != 0 || cost != 0 || extra.Data["Agame"][1] != 0)
            throw new Exception("Legacy migration");
        money = cost = .21;
        ApplyTariff(0,4.32);
        if (money != 30 || cost != 4 || extra.Data["Agame"][1] != 4 || rate != 4.32)
            throw new Exception("UAH restore");
        ApplyTariff(4,.22);
        InitTariff();
        if (money != .21 || cost != .21 || rate != .22 || writes != 2)
            throw new Exception("Currency separation");
        for (int i=0; i<codes.Length; i++) ApplyTariff(i, .22);
        ApplyTariff(0,.22);
        if (money != 30 || cost != 4 || rate != .22) throw new Exception("Currency roundtrip");
        Console.WriteLine("Price parsing, legacy migration and all 12 currencies passed");
    }
}
