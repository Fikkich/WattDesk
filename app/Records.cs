using System;
using System.Globalization;
using System.Linq;

partial class MeterEngine
{
    static bool ValidRecord(string key, double[] record)
    {
        if (string.IsNullOrEmpty(key) || record is not { Length: 9 } ||
            record.Any(x => !double.IsFinite(x)) || record[8] < 0 || record[8] >= DateTime.MaxValue.Ticks)
            return false;
        return key[0] != 'S' || DateTime.TryParseExact(key.Substring(1), "yyyyMMddHHmmss",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out _);
    }
}
