using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Text.RegularExpressions;

namespace AlbionPortaler.Client.Services;

public enum NpcapSetupResult
{
    Finished,
    RestartWindows,
    Cancelled
}

// Downloads the free Npcap installer from npcap.com and runs it. The free edition may not
// be shipped with the app or installed silently (both need a paid Npcap OEM license), so
// the official installer is fetched when the user asks for it, checked against Nmap's
// signature, and the user clicks through Npcap's own setup window.
public static class NpcapInstaller
{
    private const string Site = "https://npcap.com/";

    // Used when the download page cannot be read; the latest version on 2026-11-13.
    private const string FallbackVersion = "1.90";
    private const string Publisher = "Nmap Software LLC";

    // WinPcap API-compatible mode puts wpcap.dll where the capture library finds it without
    // restarting the app; restricting the driver to administrators would make every capture
    // ask for elevation. Both are locked in the setup window.
    private const string Options = "/winpcap_mode=enforced /admin_only=disabled";
    private const int ErrorCancelled = 1223;

    private static readonly Regex InstallerLink = new(@"dist/npcap-(\d+\.\d+)\.exe", RegexOptions.Compiled);

    // Download → signature check → setup window. Throws with a message for the user when
    // a step fails. The installer's exit code is a hint only: check Npcap is there afterwards.
    public static async Task<NpcapSetupResult> InstallAsync(IProgress<string> progress, CancellationToken cancellationToken = default)
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("AlbionPortaler");

        progress.Report("Looking for the latest Npcap…");
        var version = await FindLatestVersionAsync(http, cancellationToken) ?? FallbackVersion;

        progress.Report($"Downloading Npcap {version} from npcap.com…");
        var directory = Path.Combine(Path.GetTempPath(), "Albion Portaler");
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, $"npcap-{version}.exe");
        try
        {
            await using (var source = await http.GetStreamAsync($"{Site}dist/npcap-{version}.exe", cancellationToken))
            await using (var file = File.Create(path))
            {
                await source.CopyToAsync(file, cancellationToken);
            }

            if (!IsSignedBy(path, Publisher))
            {
                throw new InvalidOperationException($"The downloaded installer is not signed by {Publisher}, so it was not run.");
            }

            progress.Report("Finish the Npcap setup window (Yes, I Agree, Install, Finish)…");
            Process? process;
            try
            {
                process = Process.Start(new ProcessStartInfo(path, Options) { UseShellExecute = true, Verb = "runas" });
            }
            catch (Win32Exception exception) when (exception.NativeErrorCode == ErrorCancelled)
            {
                return NpcapSetupResult.Cancelled;
            }

            if (process is null)
            {
                throw new InvalidOperationException("The Npcap installer did not start.");
            }

            using (process)
            {
                await process.WaitForExitAsync(cancellationToken);
                return process.ExitCode switch
                {
                    1 => NpcapSetupResult.Cancelled,
                    3010 => NpcapSetupResult.RestartWindows,
                    _ => NpcapSetupResult.Finished
                };
            }
        }
        finally
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Still in use; the temp folder is cleaned by Windows.
            }
        }
    }

    // The highest "dist/npcap-X.YY.exe" linked from the download page, or null.
    private static async Task<string?> FindLatestVersionAsync(HttpClient http, CancellationToken cancellationToken)
    {
        try
        {
            var page = await http.GetStringAsync(Site, cancellationToken);
            return InstallerLink.Matches(page)
                .Select(match => match.Groups[1].Value)
                .MaxBy(Version.Parse);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    // A valid Authenticode signature (WinVerifyTrust) whose signer is the given publisher.
    private static bool IsSignedBy(string path, string publisher)
    {
        var fileInfo = Marshal.AllocHGlobal(Marshal.SizeOf<WinTrustFileInfo>());
        try
        {
            Marshal.StructureToPtr(new WinTrustFileInfo { StructSize = (uint)Marshal.SizeOf<WinTrustFileInfo>(), FilePath = path }, fileInfo, false);
            var data = new WinTrustData
            {
                StructSize = (uint)Marshal.SizeOf<WinTrustData>(),
                UiChoice = 2, // WTD_UI_NONE
                UnionChoice = 1, // WTD_CHOICE_FILE
                FileInfo = fileInfo
            };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            if (WinVerifyTrust(new IntPtr(-1), ref action, ref data) != 0)
            {
                return false;
            }
        }
        finally
        {
            Marshal.DestroyStructure<WinTrustFileInfo>(fileInfo);
            Marshal.FreeHGlobal(fileInfo);
        }

        using var certificate = new X509Certificate2(X509Certificate.CreateFromSignedFile(path));
        return certificate.GetNameInfo(X509NameType.SimpleName, false) == publisher;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WinTrustFileInfo
    {
        public uint StructSize;
        public string FilePath;
        public IntPtr FileHandle;
        public IntPtr KnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinTrustData
    {
        public uint StructSize;
        public IntPtr PolicyCallbackData;
        public IntPtr SipClientData;
        public uint UiChoice;
        public uint RevocationChecks;
        public uint UnionChoice;
        public IntPtr FileInfo;
        public uint StateAction;
        public IntPtr StateData;
        public IntPtr UrlReference;
        public uint ProviderFlags;
        public uint UiContext;
        public IntPtr SignatureSettings;
    }

    [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr window, ref Guid action, ref WinTrustData data);
}
