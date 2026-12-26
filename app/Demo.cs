using System;
partial class MeterEngine
{
    void Demo()
    {
        var now = DateTime.Today;
        since = now.AddDays(-64).ToString("dd.MM.yyyy", ci);
        day = now.ToString("yyyyMMdd", ci);
        tempCpu = "52 °C"; tempGpu = "59 °C"; c = 43; g = 112; displayCount=2;monitors = 50; prev = Wall();
        var rng = new Random(72); rate = 4.32; extra.Theme = 2;
        for (int i = 64; i >= 0; i--)
        {
            var d = now.AddDays(-i);
            double energy = Math.Round(0.35 + rng.NextDouble() * 3.8, 3);
            if (i == 0) energy = 1.652;
            days[d] = new[] { energy, energy * rate }; all += energy; money += energy * rate; today = energy; cost = energy * rate; uptime[d] = energy * 14000;
        }
        for (int i = 0; i < 100; i++) hist.Add((float)(150 + 55 * Math.Sin(i * .17) + 32 * rng.NextDouble() + (i > 45 && i < 85 ? 100 : 0)));
        for (int i = 0; i < 24; i++) extra.Data["H" + now.AddHours(i).ToString("yyyyMMddHH")] = new[] { i < 8 ? 0 : rng.NextDouble() * .2, 0, 0, 0, 0, 0, 0, 0, 0 };
    }
}
