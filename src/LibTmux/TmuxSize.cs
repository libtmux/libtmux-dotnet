using System.Globalization;

namespace LibTmux;

/// <summary>Represents a positive tmux extent in cells or as a percentage (1 to 100).</summary>
/// <remarks>
/// Use <see cref="Cells(int)" /> or <see cref="Percent(int)" /> to construct a
/// valid size. <see langword="default" /> carries <see cref="Value" /> zero and
/// is rejected by request initializers.
/// </remarks>
public readonly record struct TmuxSize : IParsable<TmuxSize>, ISpanParsable<TmuxSize>
{
    private TmuxSize(int value, bool isPercent)
    {
        Value = value;
        IsPercent = isPercent;
    }

    /// <summary>Gets the positive numeric value, or zero for <see langword="default" />.</summary>
    public int Value { get; }

    /// <summary>Gets whether <see cref="Value" /> is a percentage rather than a cell count.</summary>
    public bool IsPercent { get; }

    /// <summary>Creates a size measured in terminal cells.</summary>
    /// <param name="value">The positive number of cells.</param>
    /// <returns>The cell size.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value" /> is zero or negative.</exception>
    public static TmuxSize Cells(int value)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(value);
        return new TmuxSize(value, isPercent: false);
    }

    /// <summary>Creates a size expressed as a percentage from 1 to 100.</summary>
    /// <param name="value">The percentage from 1 to 100.</param>
    /// <returns>The percentage size.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value" /> is outside 1 to 100.</exception>
    public static TmuxSize Percent(int value)
    {
        if (value is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(
                nameof(value),
                value,
                "A percentage runs from 1 to 100.");
        }

        return new TmuxSize(value, isPercent: true);
    }

    /// <summary>Formats this size for display or tmux arguments.</summary>
    /// <returns><c>"{Value}%"</c> for percentages, <c>"{Value}"</c> for cells, or empty string for <see langword="default" />.</returns>
    public override string ToString() =>
        Value <= 0
            ? string.Empty
            : IsPercent
                ? string.Create(CultureInfo.InvariantCulture, $"{Value}%")
                : Value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Parses a positive cell count or percentage (1% to 100%).</summary>
    /// <param name="text">The text to parse.</param>
    /// <returns>The parsed size.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text" /> is null.</exception>
    /// <exception cref="FormatException"><paramref name="text" /> is not a valid tmux size.</exception>
    public static TmuxSize Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return TryParse(text.AsSpan(), out TmuxSize result)
            ? result
            : throw new FormatException($"'{text}' is not a positive cell count or percentage (1% to 100%).");
    }

    /// <summary>Tries to parse a positive cell count or percentage (1% to 100%).</summary>
    /// <param name="text">The text to parse.</param>
    /// <param name="result">The parsed size when this succeeds.</param>
    /// <returns><see langword="true" /> when the text was a valid size.</returns>
    public static bool TryParse(string? text, out TmuxSize result) =>
        text is not null && TryParse(text.AsSpan(), out result)
            ? true
            : SetDefault(out result);

    /// <summary>Parses a positive cell count or percentage (1% to 100%) from a span.</summary>
    /// <param name="text">The text to parse.</param>
    /// <returns>The parsed size.</returns>
    /// <exception cref="FormatException"><paramref name="text" /> is not a valid tmux size.</exception>
    public static TmuxSize Parse(ReadOnlySpan<char> text) =>
        TryParse(text, out TmuxSize result)
            ? result
            : throw new FormatException($"'{text}' is not a positive cell count or percentage (1% to 100%).");

    /// <summary>Tries to parse a positive cell count or percentage (1% to 100%) from a span.</summary>
    /// <param name="text">The text to parse.</param>
    /// <param name="result">The parsed size when this succeeds.</param>
    /// <returns><see langword="true" /> when the text was a valid size.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out TmuxSize result)
    {
        if (text.IsEmpty)
        {
            return SetDefault(out result);
        }

        bool isPercent = text[^1] == '%';
        ReadOnlySpan<char> digits = isPercent ? text[..^1] : text;
        if (digits.IsEmpty)
        {
            return SetDefault(out result);
        }

        foreach (char ch in digits)
        {
            if (!char.IsAsciiDigit(ch))
            {
                return SetDefault(out result);
            }
        }

        if (!int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out int value)
            || value <= 0
            || (isPercent && value > 100))
        {
            return SetDefault(out result);
        }

        result = new TmuxSize(value, isPercent);
        return true;
    }

    internal string ToTmuxArgument()
    {
        if (Value <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(Value),
                Value,
                "A tmux size must be constructed with TmuxSize.Cells or TmuxSize.Percent.");
        }

        return ToString();
    }

    internal static void Validate(TmuxSize? value, string parameterName)
    {
        if (value is { Value: <= 0 })
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                value,
                "A tmux size must be constructed with TmuxSize.Cells or TmuxSize.Percent.");
        }
    }

    private static bool SetDefault(out TmuxSize result)
    {
        result = default;
        return false;
    }

    static TmuxSize IParsable<TmuxSize>.Parse(string s, IFormatProvider? provider) => Parse(s);

    static bool IParsable<TmuxSize>.TryParse(string? s, IFormatProvider? provider, out TmuxSize result) =>
        TryParse(s, out result);

    static TmuxSize ISpanParsable<TmuxSize>.Parse(ReadOnlySpan<char> s, IFormatProvider? provider) =>
        Parse(s);

    static bool ISpanParsable<TmuxSize>.TryParse(
        ReadOnlySpan<char> s,
        IFormatProvider? provider,
        out TmuxSize result) =>
        TryParse(s, out result);
}
