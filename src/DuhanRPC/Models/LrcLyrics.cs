using System.Globalization;
using System.Text.RegularExpressions;

namespace DuhanRPC.Models;

public sealed record LyricLine(TimeSpan Time, string Text);

public sealed partial class LrcLyrics
{
    public IReadOnlyList<LyricLine> Lines { get; }

    private LrcLyrics(List<LyricLine> lines) => Lines = lines;

    public int IndexAt(TimeSpan position)
    {
        int lo = 0, hi = Lines.Count - 1, result = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (Lines[mid].Time <= position)
            {
                result = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return result;
    }

    public static LrcLyrics? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var lines = new List<LyricLine>();
        var offsetMs = 0;

        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim('\r', ' ', '\t', '\uFEFF');
            if (line.Length == 0)
                continue;

            var offsetMatch = OffsetTag().Match(line);
            if (offsetMatch.Success)
            {
                int.TryParse(offsetMatch.Groups[1].Value, NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture, out offsetMs);
                continue;
            }

            var tags = TimeTag().Matches(line);
            if (tags.Count == 0)
                continue;

            var content = WordTag().Replace(TimeTag().Replace(line, string.Empty), string.Empty).Trim();
            if (content.Length == 0)
                content = "♪";

            foreach (Match tag in tags)
            {
                var minutes = int.Parse(tag.Groups[1].Value, CultureInfo.InvariantCulture);
                var seconds = int.Parse(tag.Groups[2].Value, CultureInfo.InvariantCulture);

                var fraction = 0.0;
                var f = tag.Groups[3].Value;
                if (f.Length > 0)
                    fraction = int.Parse(f, CultureInfo.InvariantCulture) / Math.Pow(10, f.Length);

                var time = TimeSpan.FromSeconds(minutes * 60 + seconds + fraction)
                           - TimeSpan.FromMilliseconds(offsetMs);
                if (time < TimeSpan.Zero)
                    time = TimeSpan.Zero;

                lines.Add(new LyricLine(time, content));
            }
        }

        if (lines.Count < 2)
            return null;

        var sorted = lines.Select((l, i) => (l, i)).OrderBy(x => x.l.Time).ThenBy(x => x.i).Select(x => x.l).ToList();
        return new LrcLyrics(sorted);
    }

    [GeneratedRegex(@"^\[offset:\s*([+-]?\d+)\s*\]", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetTag();

    [GeneratedRegex(@"\[(\d{1,3}):(\d{1,2})(?:[.:](\d{1,3}))?\]")]
    private static partial Regex TimeTag();

    [GeneratedRegex(@"<\d{1,3}:\d{1,2}(?:[.:]\d{1,3})?>")]
    private static partial Regex WordTag();
}
