using System.Globalization;
using System.Text.RegularExpressions;

namespace NorthPole.Hotline.Workshop;

/// <summary>
/// A raw quantity from a Workshop API record, in the JSON shape the API serves it in: a plain
/// integer such as <c>350</c> or <c>-40</c> is a number, an empty value is null, and anything else,
/// such as <c>1200 gifts</c> or <c>heaps</c>, is text. The default value is null.
/// </summary>
public readonly partial record struct RawQuantity
{
    private RawQuantity(long? number, string? text)
    {
        Number = number;
        Text = text;
    }

    /// <summary>The value, when the raw text is a plain integer.</summary>
    public long? Number { get; }

    /// <summary>The raw text, when it is not empty and not a plain integer.</summary>
    public string? Text { get; }

    public bool IsNull => Number is null && Text is null;

    public static RawQuantity From(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return default;
        }

        // An integer too large for a long stays text rather than losing its value.
        if (
            PlainInteger().IsMatch(raw)
            && long.TryParse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
        )
        {
            return new RawQuantity(number, null);
        }

        return new RawQuantity(null, raw);
    }

    // \z, not $, so a value with a trailing line break stays text.
    [GeneratedRegex(@"^-?[0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainInteger();
}
