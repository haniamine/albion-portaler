using System.Globalization;
using System.Text;

namespace AlbionPortaler.Client.Services.Albion;

public static class PhotonParameters
{
    public static string? ReadString(Dictionary<byte, object> parameters, byte key)
    {
        if (!parameters.TryGetValue(key, out var value) || value is null)
        {
            return null;
        }

        var text = value switch
        {
            string stringValue => stringValue,
            byte[] bytes => Encoding.UTF8.GetString(bytes),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture)
        };

        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    public static long? ReadInteger(Dictionary<byte, object> parameters, byte key)
    {
        if (!parameters.TryGetValue(key, out var value))
        {
            return null;
        }

        return value switch
        {
            byte number => number,
            short number => number,
            int number => number,
            long number => number,
            _ => null
        };
    }
}
