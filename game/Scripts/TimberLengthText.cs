using System.Globalization;

public static class TimberLengthText
{
    public static string Format(TimberLength length) => $"{FormatValue(length)} {length.Unit}";

    public static string FormatValue(TimberLength length)
    {
        var whole = length.Quarters / length.Denominator;
        var fraction = (length.Quarters % length.Denominator) switch
        {
            1 => "¼",
            2 => "½",
            3 => "¾",
            _ => ""
        };

        return whole == 0 && fraction.Length > 0
            ? fraction
            : whole.ToString(CultureInfo.InvariantCulture) + fraction;
    }
}
