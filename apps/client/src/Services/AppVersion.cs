using System.Reflection;

namespace AlbionPortaler.Client.Services;

public static class AppVersion
{
    // The <Version> of AlbionPortaler.Client.csproj, e.g. "0.1.0" (without the "+commit" the SDK may append).
    public static string Current { get; } = Read();

    private static string Read()
    {
        var informational = typeof(AppVersion).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        var version = informational ?? typeof(AppVersion).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";
        var plus = version.IndexOf('+');
        return plus >= 0 ? version[..plus] : version;
    }
}
