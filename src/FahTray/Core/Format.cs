// fah-tray: Windows tray app for the local Folding@home client.
// Copyright (C) 2026 Gunnar René Øie
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Globalization;
using System.Text.RegularExpressions;

namespace FahTray.Core;

public static partial class Format
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Thousands separated with commas, like the mockup: 2,481,203.</summary>
    public static string Number(double n) => Math.Round(n).ToString("#,0", Inv);

    /// <summary>Short interval like Web Control: 45s, 3m 05s, 5h 41m, 2d 04h.</summary>
    public static string Interval(double secs)
    {
        if (double.IsNaN(secs) || double.IsInfinity(secs)) return "???";
        if (secs < 0) return "-" + Interval(-secs);
        long s = (long)secs;
        if (secs < 60) return $"{Math.Round(secs)}s";
        if (secs < 3600) return $"{s / 60}m {s % 60:00}s";
        if (secs < 86400) return $"{s / 3600}h {s % 3600 / 60:00}m";
        return $"{s / 86400}d {s % 86400 / 3600:00}h";
    }

    /// <summary>Long interval like FAHControl: 6 hours 16 mins, 4 mins 10 secs.</summary>
    public static string LongInterval(double secs)
    {
        if (double.IsNaN(secs) || double.IsInfinity(secs) || secs < 0) return "unknown";
        long s = (long)Math.Round(secs);
        static string P(long n, string unit) => $"{n} {unit}{(n == 1 ? "" : "s")}";
        if (s < 60) return P(s, "sec");
        if (s < 3600) return s % 60 == 0 ? P(s / 60, "min") : $"{P(s / 60, "min")} {P(s % 60, "sec")}";
        if (s < 86400) return $"{P(s / 3600, "hour")} {P(s % 3600 / 60, "min")}";
        return $"{P(s / 86400, "day")} {P(s % 86400 / 3600, "hour")}";
    }

    [GeneratedRegex(@"(\d+(?:\.\d+)?)\s*([a-zA-Z]+)\s*")]
    private static partial Regex IntervalPart();

    /// <summary>Parses the client's interval strings ("6h 16m", "45s", "2d 3h").</summary>
    public static double? ParseInterval(string text)
    {
        double secs = 0;
        int matched = 0;
        foreach (Match m in IntervalPart().Matches(text))
        {
            double n = double.Parse(m.Groups[1].Value, Inv);
            secs += char.ToLowerInvariant(m.Groups[2].Value[0]) switch
            {
                'y' => n * 365 * 86400,
                'd' => n * 86400,
                'h' => n * 3600,
                'm' => n * 60,
                's' => n,
                _ => double.NaN,
            };
            matched += m.Length;
        }
        if (matched == 0 || matched != text.Trim().Length || double.IsNaN(secs)) return null;
        return secs;
    }

    /// <summary>GTX 1050 Ti from NVIDIA GeForce GTX 1050 Ti; RX 580 from AMD Radeon RX 580.</summary>
    public static string ShortGpuName(string description)
    {
        var s = description.Trim();
        foreach (var prefix in new[] { "NVIDIA", "AMD", "Intel(R)", "Intel" })
            if (s.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase)) { s = s[(prefix.Length + 1)..]; break; }
        foreach (var prefix in new[] { "GeForce", "Radeon", "Arc" })
            if (s.StartsWith(prefix + " ", StringComparison.OrdinalIgnoreCase)) { s = s[(prefix.Length + 1)..]; break; }
        return s.Length > 0 ? s : description;
    }

    public static string Plural(int n, string unit) => $"{n} {unit}{(n == 1 ? "" : "s")}";
}
