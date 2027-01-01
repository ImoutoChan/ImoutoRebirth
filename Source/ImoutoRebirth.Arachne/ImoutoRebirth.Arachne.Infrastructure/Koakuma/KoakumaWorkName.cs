using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ImoutoRebirth.Arachne.Infrastructure.Koakuma;

public static partial class KoakumaWorkName
{
    private static readonly IReadOnlyDictionary<string, string> IssueNumberKinds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["vol"] = "volume",
        ["volume"] = "volume",
        ["chapter"] = "chapter",
        ["chn"] = "chapter",
        ["ch"] = "chapter",
        ["part"] = "part",
    };

    private static readonly (string Numerals, int Value)[] RomanNumerals =
    [
        ("L", 50),
        ("XL", 40),
        ("X", 10),
        ("IX", 9),
        ("V", 5),
        ("IV", 4),
        ("I", 1),
    ];

    public static IReadOnlyList<string> QueryTokens(string name)
        => Tokens(name).Where(IsSearchTerm).ToArray();

    public static IReadOnlyList<string> Tokens(string value)
        => SearchTermRegex()
            .Matches(value)
            .Select(x => x.Value.ToLowerInvariant())
            .ToArray();

    public static bool IsNumberToken(string token)
        => token.All(char.IsAsciiDigit);

    public static IReadOnlyList<string> TitleTokens(string name)
        => Tokens(RemoveIssueMarkers(WithoutBrackets(name)))
            .Where(IsTitleWord)
            .ToArray();

    public static IReadOnlyList<string> BracketTokens(string name)
        => BracketGroupsRegex()
            .Matches(name)
            .SelectMany(x => Tokens(x.Value))
            .ToArray();

    public static IReadOnlyCollection<IssueNumber> IssueNumbers(string name)
    {
        var withoutMarkers = RemoveIssueMarkers(name);

        var marked = IssueMarkerRegex()
            .Matches(name)
            .Select(x => CreateIssueNumber(IssueNumberKinds[x.Groups["kind"].Value], x.Groups["number"].Value))
            .OfType<IssueNumber>()
            .ToList();

        var writtenNumbers = StandaloneNumberRegex()
            .Matches(WithoutBrackets(withoutMarkers))
            .Where(x => !IsYear(int.Parse(x.Groups["number"].Value, NumberStyles.None, CultureInfo.InvariantCulture)))
            .Select(x => CreateIssueNumber("number", x.Groups["number"].Value))
            .OfType<IssueNumber>()
            .ToList();

        return [.. marked, .. writtenNumbers];
    }

    private static bool IsSearchTerm(string token)
    {
        const int minLatinTokenLength = 3;

        return IsNumberToken(token) || !IsLatinScript(token) || token.Length >= minLatinTokenLength;
    }

    private static bool IsLatinScript(string token)
        => token.All(char.IsAscii);

    private static string WithoutBrackets(string name)
        => BracketGroupsRegex().Replace(name, " ");

    private static string RemoveIssueMarkers(string name)
        => IssueMarkerRegex().Replace(name, x => TryParseIssueNumber(x.Groups["number"].Value, out _) ? " " : x.Value);

    private static IssueNumber? CreateIssueNumber(string kind, string value)
        => TryParseIssueNumber(value, out var number)
            ? new IssueNumber(kind, number)
            : null;

    private static bool IsYear(int number)
        => number is >= 1900 and <= 2099;

    private static bool TryParseIssueNumber(string value, out int number)
        => int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out number)
           || TryParseRoman(value, out number);

    private static bool TryParseRoman(string value, out int number)
    {
        number = ParseRoman(value);

        return number > 0
               && ToRoman(number).Equals(value, StringComparison.OrdinalIgnoreCase);
    }

    private static int ParseRoman(string value)
    {
        var roman = value.ToUpperInvariant();
        var number = 0;

        foreach (var (numerals, numeralValue) in RomanNumerals)
        {
            while (roman.StartsWith(numerals, StringComparison.Ordinal))
            {
                number += numeralValue;
                roman = roman[numerals.Length..];
            }
        }

        return roman.Length == 0 ? number : 0;
    }

    private static string ToRoman(int number)
    {
        var roman = new StringBuilder();

        foreach (var (numerals, numeralValue) in RomanNumerals)
        {
            while (number >= numeralValue)
            {
                roman.Append(numerals);
                number -= numeralValue;
            }
        }

        return roman.ToString();
    }

    private static bool IsTitleWord(string token)
        => !IssueNumberKinds.ContainsKey(token)
           && (!IsNumberToken(token) || IsYearText(token));

    private static bool IsYearText(string token)
        => int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
           && IsYear(number);

    [GeneratedRegex(@"[\p{L}\p{N}]+")]
    private static partial Regex SearchTermRegex();

    [GeneratedRegex(@"\b(?<kind>vol(?:ume)?|chapter|chn|ch|part)\b[.\s-]*(?<number>[0-9]{1,4}|[ivxl]+)(?![\p{L}\p{N}])", RegexOptions.IgnoreCase)]
    private static partial Regex IssueMarkerRegex();

    [GeneratedRegex(@"(?<![\p{L}\p{N}])(?<number>[0-9]{1,4})(?![\p{L}\p{N}])")]
    private static partial Regex StandaloneNumberRegex();

    [GeneratedRegex(@"\[[^\]]*\]|\([^)]*\)|\{[^}]*\}")]
    private static partial Regex BracketGroupsRegex();
}

public readonly record struct IssueNumber(string Kind, int Value);
