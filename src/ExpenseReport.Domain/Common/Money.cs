using System.Globalization;
using System.Text.RegularExpressions;

namespace ExpenseReport.Domain.Common;

/// <summary>
/// Денежная сумма в рублях. Хранится в копейках целым числом, чтобы итоги сходились до копейки
/// и не было ошибок округления, как у <see cref="double"/>.
/// </summary>
public readonly partial record struct Money(long Kopecks) : IComparable<Money>
{
    private static readonly NumberFormatInfo DisplayFormat = new()
    {
        NumberGroupSeparator = " ",
        NumberDecimalSeparator = ",",
        NumberGroupSizes = [3],
        NegativeSign = "-",
    };

    public static readonly Money Zero = new(0);

    public decimal Rubles => Kopecks / 100m;

    public bool IsPositive => Kopecks > 0;

    public static Money FromRubles(decimal rubles)
    {
        var kopecks = rubles * 100m;
        if (kopecks != decimal.Truncate(kopecks))
        {
            throw new ArgumentException("Сумма не может содержать больше двух знаков после запятой.", nameof(rubles));
        }

        return new Money(decimal.ToInt64(kopecks));
    }

    /// <summary>
    /// Разбирает сумму в типичных для чеков форматах: «3490», «3 490,00», «3490.5», «3 490,00 ₽», «1 234 руб.».
    /// Если строку нельзя разобрать однозначно, возвращает <c>false</c>: значение не придумывается.
    /// </summary>
    public static bool TryParse(string? text, out Money money)
    {
        money = Zero;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var match = AmountPattern().Match(text.Trim());
        if (!match.Success)
        {
            return false;
        }

        var integerDigits = WhitespacePattern().Replace(match.Groups["int"].Value, string.Empty);
        var fraction = match.Groups["frac"].Success ? match.Groups["frac"].Value.PadRight(2, '0') : "00";

        if (!long.TryParse(integerDigits, NumberStyles.None, CultureInfo.InvariantCulture, out var rubles)
            || rubles > long.MaxValue / 100 - 1)
        {
            return false;
        }

        var kopecks = rubles * 100 + int.Parse(fraction, NumberStyles.None, CultureInfo.InvariantCulture);
        money = new Money(match.Groups["sign"].Success ? -kopecks : kopecks);
        return true;
    }

    public static Money Sum(IEnumerable<Money> values) => new(values.Sum(v => v.Kopecks));

    public static Money operator +(Money left, Money right) => new(checked(left.Kopecks + right.Kopecks));

    public static Money operator -(Money left, Money right) => new(checked(left.Kopecks - right.Kopecks));

    public static bool operator <(Money left, Money right) => left.Kopecks < right.Kopecks;

    public static bool operator >(Money left, Money right) => left.Kopecks > right.Kopecks;

    public static bool operator <=(Money left, Money right) => left.Kopecks <= right.Kopecks;

    public static bool operator >=(Money left, Money right) => left.Kopecks >= right.Kopecks;

    public int CompareTo(Money other) => Kopecks.CompareTo(other.Kopecks);

    /// <summary>Формат для людей: «3 490,00».</summary>
    public override string ToString() => Rubles.ToString("N2", DisplayFormat);

    [GeneratedRegex(
        @"^(?<sign>-)?\s*(?<int>\d{1,3}(?:[ \u00A0\u202F]\d{3})+|\d+)(?:[.,](?<frac>\d{1,2}))?\s*(?:₽|руб\.?|р\.?|rub)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AmountPattern();

    [GeneratedRegex(@"\s")]
    private static partial Regex WhitespacePattern();
}
