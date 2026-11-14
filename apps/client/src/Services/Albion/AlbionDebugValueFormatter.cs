using System.Globalization;
using System.Text;

namespace AlbionPortaler.Client.Services.Albion;

public static class AlbionDebugValueFormatter
{
    public static IReadOnlyDictionary<string, object?> FormatParameters(Dictionary<byte, object> parameters)
    {
        return parameters
            .OrderBy(pair => pair.Key)
            .ToDictionary(
                pair => pair.Key.ToString(CultureInfo.InvariantCulture),
                pair => FormatValue(pair.Value, depth: 0));
    }

    public static object? FormatValue(object? value, int depth)
    {
        if (value is null)
        {
            return null;
        }

        if (depth > 8)
        {
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        return value switch
        {
            string text => text,
            byte[] bytes => FormatBytes(bytes),
            bool boolean => boolean,
            byte number => number,
            short number => number,
            int number => number,
            long number => number,
            float number => number,
            double number => number,
            decimal number => number,
            DateTime dateTime => dateTime.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture),
            System.Collections.IDictionary dictionary => FormatDictionary(dictionary, depth + 1),
            System.Collections.IEnumerable enumerable => FormatEnumerable(enumerable, depth + 1),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)
        };
    }

    private static object FormatBytes(byte[] bytes)
    {
        var utf8 = Encoding.UTF8.GetString(bytes);
        var printable = ToPrintableText(utf8);

        return new
        {
            length = bytes.Length,
            text = printable,
            hex = Convert.ToHexString(bytes)
        };
    }

    private static IReadOnlyDictionary<string, object?> FormatDictionary(
        System.Collections.IDictionary dictionary,
        int depth)
    {
        var formatted = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (System.Collections.DictionaryEntry entry in dictionary)
        {
            var key = Convert.ToString(entry.Key, CultureInfo.InvariantCulture) ?? "";
            formatted[key] = FormatValue(entry.Value, depth);
        }

        return formatted;
    }

    private static IReadOnlyList<object?> FormatEnumerable(
        System.Collections.IEnumerable enumerable,
        int depth)
    {
        var formatted = new List<object?>();
        foreach (var item in enumerable)
        {
            formatted.Add(FormatValue(item, depth));
        }

        return formatted;
    }

    public static string ToPrintableText(string text)
    {
        var builder = new StringBuilder(text.Length);
        var previousWasSpace = false;

        foreach (var character in text)
        {
            if (char.IsControl(character))
            {
                if (!previousWasSpace)
                {
                    builder.Append(' ');
                    previousWasSpace = true;
                }

                continue;
            }

            builder.Append(character);
            previousWasSpace = char.IsWhiteSpace(character);
        }

        return builder.ToString().Trim();
    }
}
