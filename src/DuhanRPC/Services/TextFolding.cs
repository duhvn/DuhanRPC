using System.Text;
using System.Text.RegularExpressions;

namespace DuhanRPC.Services;

internal static partial class TextFolding
{
    private static readonly Dictionary<char, char> SmallCaps = new()
    {
        ['\u1D00'] = 'a', ['\u0299'] = 'b', ['\u1D04'] = 'c', ['\u1D05'] = 'd', ['\u1D07'] = 'e',
        ['\uA730'] = 'f', ['\u0262'] = 'g', ['\u029C'] = 'h', ['\u026A'] = 'i', ['\u1D0A'] = 'j',
        ['\u1D0B'] = 'k', ['\u029F'] = 'l', ['\u1D0D'] = 'm', ['\u0274'] = 'n', ['\u1D0F'] = 'o',
        ['\u1D18'] = 'p', ['\uA7AF'] = 'q', ['\u0280'] = 'r', ['\uA731'] = 's', ['\u1D1B'] = 't',
        ['\u1D1C'] = 'u', ['\u1D20'] = 'v', ['\u1D21'] = 'w', ['\u028F'] = 'y', ['\u1D22'] = 'z'
    };

    private static readonly Dictionary<char, char> Lookalikes = new()
    {
        ['\u0410'] = 'A',
        ['\u0412'] = 'B',
        ['\u0415'] = 'E',
        ['\u041A'] = 'K',
        ['\u041C'] = 'M',
        ['\u041D'] = 'H',
        ['\u041E'] = 'O',
        ['\u0420'] = 'P',
        ['\u0421'] = 'C',
        ['\u0422'] = 'T',
        ['\u0425'] = 'X',
        ['\u0423'] = 'Y',
        ['\u0406'] = 'I',
        ['\u0408'] = 'J',
        ['\u0405'] = 'S',
        ['\u0430'] = 'a',
        ['\u0435'] = 'e',
        ['\u043E'] = 'o',
        ['\u0440'] = 'p',
        ['\u0441'] = 'c',
        ['\u0445'] = 'x',
        ['\u0443'] = 'y',
        ['\u0456'] = 'i',
        ['\u0458'] = 'j',
        ['\u0455'] = 's',
        ['\u04CF'] = 'l',
        ['\u0391'] = 'A',
        ['\u0392'] = 'B',
        ['\u0395'] = 'E',
        ['\u0396'] = 'Z',
        ['\u0397'] = 'H',
        ['\u0399'] = 'I',
        ['\u039A'] = 'K',
        ['\u039C'] = 'M',
        ['\u039D'] = 'N',
        ['\u039F'] = 'O',
        ['\u03A1'] = 'P',
        ['\u03A4'] = 'T',
        ['\u03A5'] = 'Y',
        ['\u03A7'] = 'X',
        ['\u03BF'] = 'o',
        ['\u03BD'] = 'v',
        ['\u03C1'] = 'p',
        ['\u03B9'] = 'i',
        ['\u03BA'] = 'k'
    };

    public static string Fold(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return string.Empty;

        var normalized = text.Normalize(NormalizationForm.FormKC);

        var sb = new StringBuilder(normalized.Length);
        for (var i = 0; i < normalized.Length; i++)
        {
            int cp = char.ConvertToUtf32(normalized, i);
            if (char.IsHighSurrogate(normalized[i]))
                i++;

            sb.Append(MapCodePoint(cp));
        }

        var folded = Invisible().Replace(FixMixedScripts(sb.ToString()), string.Empty);
        return Spaces().Replace(folded, " ").Trim();
    }

    private static string MapCodePoint(int cp)
    {
        if (cp >= 0x1F150 && cp <= 0x1F169) return ((char)('A' + (cp - 0x1F150))).ToString();
        if (cp >= 0x1F170 && cp <= 0x1F189) return ((char)('A' + (cp - 0x1F170))).ToString();
        if (cp >= 0x1F1E6 && cp <= 0x1F1FF) return ((char)('A' + (cp - 0x1F1E6))).ToString();
        if (cp >= 0xE0020 && cp <= 0xE007E) return ((char)(cp - 0xE0000)).ToString();

        if (cp <= 0xFFFF && SmallCaps.TryGetValue((char)cp, out var plain))
            return plain.ToString();

        return char.ConvertFromUtf32(cp);
    }

    private static string FixMixedScripts(string text)
    {
        var hasLatin = false;
        var hasOther = false;
        foreach (var ch in text)
        {
            if (ch is >= 'A' and <= 'Z' or >= 'a' and <= 'z') hasLatin = true;
            else if (Lookalikes.ContainsKey(ch)) hasOther = true;
        }

        if (!hasLatin || !hasOther)
            return text;

        var words = text.Split(' ');
        for (var w = 0; w < words.Length; w++)
        {
            var word = words[w];
            var latin = word.Any(c => c is >= 'A' and <= 'Z' or >= 'a' and <= 'z');
            var other = word.Any(Lookalikes.ContainsKey);
            if (!latin || !other)
                continue;

            var chars = word.ToCharArray();
            for (var i = 0; i < chars.Length; i++)
            {
                if (Lookalikes.TryGetValue(chars[i], out var latinChar))
                    chars[i] = latinChar;
            }

            words[w] = new string(chars);
        }

        return string.Join(' ', words);
    }

    [GeneratedRegex("[\u200B-\u200D\u2060\uFEFF\u00AD]")]
    private static partial Regex Invisible();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
