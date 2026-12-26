using System;
using System.IO;
using System.Linq;
partial class MeterEngine
{
    static string language = "RU";
    static readonly string[][] words = new StreamReader(typeof(MeterEngine).Assembly.GetManifestResourceStream("Desk.strings.txt")).ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(x => x.TrimEnd('\r').Split('|')).OrderByDescending(a => a[0].Length).ToArray();
    static string L(string text)
    {
        if (text == null || language == "RU") return text;
        int idx = language == "UK" ? 1 : 2;
        foreach (var a in words) if (a.Length == 3 && (a[0].Length > 2 || text == a[0] || a[0] == "Вт" || a[0] == "мин") && text.Contains(a[0])) text = text.Replace(a[0], a[idx]);
        return text;
    }
}
