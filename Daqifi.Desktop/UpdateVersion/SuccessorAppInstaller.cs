using Daqifi.Desktop.Common.Loggers;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Daqifi.Desktop.UpdateVersion;

/// <summary>
/// Installs the new DAQiFi app from its GitHub release and removes DAQiFi Desktop.
/// </summary>
/// <remarks>
/// The order is deliberate: the new app is installed and confirmed on disk before anything is removed.
/// The two installers share no files, folders or shortcuts, so they can be on the PC together.
/// </remarks>
public sealed class SuccessorAppInstaller : ISuccessorAppInstaller
{
    #region Constants
    /// <summary>Where a user can download the new app by hand.</summary>
    public const string DOWNLOAD_PAGE_URL = "https://github.com/daqifi/daqifi-app/releases/latest";

    private const string LATEST_RELEASE_API_URL = "https://api.github.com/repos/daqifi/daqifi-app/releases/latest";

    /// <summary>
    /// The UpgradeCode in <c>Daqifi.Desktop.Setup/DAQifiDesktopSetup/Product.wxs</c>. It is the same in
    /// every DAQiFi Desktop release, so it finds the installed product whatever its version.
    /// </summary>
    private const string DESKTOP_UPGRADE_CODE = "{ACA4F4E1-6DBB-47C0-A829-84AA1536C147}";

    private const string DIGEST_PREFIX = "sha256:";
    private const int DOWNLOAD_BUFFER_SIZE = 81920;

    private const int ERROR_SUCCESS = 0;
    private const int ERROR_INSTALL_USEREXIT = 1602;
    private const int ERROR_INSTALL_FAILURE = 1603;
    private const int ERROR_INSTALL_ALREADY_RUNNING = 1618;
    private const int ERROR_SUCCESS_REBOOT_INITIATED = 1641;
    private const int ERROR_SUCCESS_REBOOT_REQUIRED = 3010;

    /// <summary>How long a download may go without receiving anything before it counts as failed.</summary>
    private static readonly TimeSpan DownloadStallTimeout = TimeSpan.FromSeconds(60);
    #endregion

    #region Private Fields
    private readonly AppLogger _appLogger = AppLogger.Instance;
    private readonly HttpMessageHandler? _httpMessageHandler;
    private readonly Architecture _architecture;
    private readonly Func<string, Task<int>> _runMsiexec;
    private readonly Func<string?> _findInstalledApp;
    private readonly Func<string?> _findCurrentUserApp;
    private readonly Func<bool> _isInteractiveUser;
    #endregion

    #region Constructor
    /// <summary>
    /// Initializes a new instance of <see cref="SuccessorAppInstaller"/>. The parameters replace the
    /// network, the CPU type, Windows Installer and the installed-app lookup in tests.
    /// </summary>
    /// <param name="httpMessageHandler">HTTP handler; <c>null</c> uses the network.</param>
    /// <param name="architecture">CPU type to install for; <c>null</c> uses this PC's.</param>
    /// <param name="runMsiexec">Runs msiexec with the given arguments and returns its exit code.</param>
    /// <param name="findInstalledApp">Returns the path of the new app's whole-PC copy, or <c>null</c>.</param>
    /// <param name="findCurrentUserApp">Returns the path of this account's own copy, or <c>null</c>.</param>
    /// <param name="isInteractiveUser">Whether this process runs as the person at the screen.</param>
    public SuccessorAppInstaller(
        HttpMessageHandler? httpMessageHandler = null,
        Architecture? architecture = null,
        Func<string, Task<int>>? runMsiexec = null,
        Func<string?>? findInstalledApp = null,
        Func<string?>? findCurrentUserApp = null,
        Func<bool>? isInteractiveUser = null)
    {
        _httpMessageHandler = httpMessageHandler;
        // The OS, not the process: this app is x64 and runs under emulation on Windows on ARM.
        _architecture = architecture ?? RuntimeInformation.OSArchitecture;
        _runMsiexec = runMsiexec ?? RunMsiexecAsync;
        _findInstalledApp = findInstalledApp
            ?? (() => FindInstalledApp(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)));
        _findCurrentUserApp = findCurrentUserApp
            ?? (() => FindInstalledApp(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)));
        _isInteractiveUser = isInteractiveUser ?? InteractiveUser.IsCurrentProcessUser;
    }
    #endregion

    #region Public Methods
    /// <inheritdoc />
    public bool IsInstalled => _findInstalledApp() != null;

    /// <inheritdoc />
    public bool IsInstalledForCurrentUserOnly => !IsInstalled && FindInteractiveUserApp() != null;

    /// <inheritdoc />
    public async Task InstallAsync(
        IProgress<int>? downloadProgress = null, CancellationToken cancellationToken = default)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"DAQiFi-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(folder);
            var msiPath = Path.Combine(folder, "DAQiFi.msi");

            var (url, sha256) = await FindInstallerAsync(cancellationToken);
            await DownloadAsync(url, msiPath, downloadProgress, cancellationToken);

            // This process is elevated and the temp folder is not protected, so the file stays open,
            // with writes and deletes denied, from before the hash check until Windows Installer is done.
            // Otherwise another program could swap it in between.
            await using var verified = new FileStream(msiPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            var actual = Convert.ToHexString(await SHA256.HashDataAsync(verified, cancellationToken));
            if (!actual.Equals(sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new SuccessorAppInstallException("The download was damaged. Try again.");
            }

            // ALLUSERS=1 installs for the whole PC, as DAQiFi Desktop is. Without it, /passive installs
            // into the profile of the administrator account that approved the UAC prompt, which on a
            // managed PC is not the person using the app.
            var exitCode = await _runMsiexec($"/i \"{msiPath}\" ALLUSERS=1 /passive /norestart");
            ThrowIfInstallFailed(exitCode);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException
                                       or UnauthorizedAccessException)
        {
            throw new SuccessorAppInstallException(
                "The new app could not be downloaded. Check your internet connection.", ex);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SuccessorAppInstallException("The download stopped responding. Try again.", ex);
        }
        finally
        {
            TryDelete(folder);
        }
    }

    /// <inheritdoc />
    public void RemoveThisAppAndOpenSuccessor(bool allowCurrentUserCopy)
    {
        var successor = FindSuccessor(allowCurrentUserCopy);
        if (successor == null)
        {
            // Never remove the only DAQiFi app on the PC.
            _appLogger.Warning("The new DAQiFi app was not found, so DAQiFi Desktop was not removed.");
            return;
        }

        try
        {
            // Null for a copy that was not installed by the MSI (a developer build): nothing to remove.
            var productCode = FindInstalledDesktopProductCode();
            if (productCode != null)
            {
                StartUninstallAfterExit(productCode);
            }

            // Through Explorer, so the new app starts as the signed-in user and not elevated like this one.
            var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            using var launch = Process.Start(CreateStartInfo(explorer, $"\"{successor}\""));
        }
        catch (Exception ex)
        {
            _appLogger.Error(ex, "Failed to hand over to the new DAQiFi app");
        }
    }
    #endregion

    #region Private Methods
    /// <summary>The copy of the new app to hand over to, or <c>null</c> when DAQiFi Desktop must stay.</summary>
    internal string? FindSuccessor(bool allowCurrentUserCopy) =>
        _findInstalledApp() ?? (allowCurrentUserCopy ? FindInteractiveUserApp() : null);

    /// <summary>The own copy of the person at the screen, never that of an administrator who approved UAC.</summary>
    private string? FindInteractiveUserApp() => _isInteractiveUser() ? _findCurrentUserApp() : null;

    private static string MsiexecPath => Path.Combine(Environment.SystemDirectory, "msiexec.exe");

    private HttpClient CreateClient()
    {
        var client = _httpMessageHandler == null
            ? new HttpClient()
            : new HttpClient(_httpMessageHandler, disposeHandler: false);
        // The GitHub API refuses a request that has no User-Agent.
        client.DefaultRequestHeaders.Add("User-Agent", "DAQiFi-Desktop");
        return client;
    }

    private async Task<(string Url, string Sha256)> FindInstallerAsync(CancellationToken cancellationToken)
    {
        using var client = CreateClient();
        var release = JObject.Parse(await client.GetStringAsync(LATEST_RELEASE_API_URL, cancellationToken));

        var suffix = _architecture == Architecture.Arm64 ? "-win-arm64.msi" : "-win-x64.msi";
        var asset = (release["assets"] as JArray)?.FirstOrDefault(
            a => a["name"]?.ToString().EndsWith(suffix, StringComparison.OrdinalIgnoreCase) == true);
        var url = asset?["browser_download_url"]?.ToString();
        var digest = asset?["digest"]?.ToString();

        if (string.IsNullOrEmpty(url)
            || digest?.StartsWith(DIGEST_PREFIX, StringComparison.OrdinalIgnoreCase) != true)
        {
            throw new SuccessorAppInstallException("The latest release has no installer that can be verified.");
        }

        return (url, digest[DIGEST_PREFIX.Length..]);
    }

    private async Task DownloadAsync(
        string url, string path, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        using var client = CreateClient();
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;

        // HttpClient.Timeout stops applying once the headers are in, so a stall needs its own limit.
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);

        var buffer = new byte[DOWNLOAD_BUFFER_SIZE];
        long received = 0;
        while (true)
        {
            stall.CancelAfter(DownloadStallTimeout);
            var read = await source.ReadAsync(buffer, stall.Token);
            if (read == 0)
            {
                break;
            }

            await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            received += read;
            if (total > 0)
            {
                progress?.Report((int)(received * 100 / total.Value));
            }
        }
    }

    private void ThrowIfInstallFailed(int exitCode)
    {
        switch (exitCode)
        {
            case ERROR_SUCCESS or ERROR_SUCCESS_REBOOT_REQUIRED or ERROR_SUCCESS_REBOOT_INITIATED when IsInstalled:
                return;
            case ERROR_INSTALL_USEREXIT:
                throw new SuccessorAppInstallException("The installation was cancelled.");
            case ERROR_INSTALL_ALREADY_RUNNING:
                throw new SuccessorAppInstallException(
                    "Windows is busy with another installation. Try again when it finishes.");
            case ERROR_INSTALL_FAILURE when _findCurrentUserApp() != null:
                // Windows Installer tried to repair this account's own copy instead of adding the whole-PC one.
                throw new SuccessorAppInstallException(
                    "The new app is already installed for the account that gave administrator permission. "
                    + "Uninstall it from that account, then click Switch again.");
            default:
                throw new SuccessorAppInstallException(
                    $"The new app could not be installed (Windows Installer code {exitCode}).");
        }
    }

    /// <summary>
    /// The new app's launcher under <paramref name="root"/>, or <c>null</c>: Program Files for a whole-PC
    /// install, the local application data for one Windows account. These are the installer's fixed
    /// locations; it registers no path that a silent install could change.
    /// </summary>
    /// <param name="root">The folder that the installer puts the app in.</param>
    internal static string? FindInstalledApp(string root)
    {
        var path = Path.Combine(root, "Daqifi.App", "DAQiFi.exe");
        return File.Exists(path) ? path : null;
    }

    private static string? FindInstalledDesktopProductCode()
    {
        var productCode = new char[39]; // A braced GUID and its terminator.
        var result = MsiEnumRelatedProducts(DESKTOP_UPGRADE_CODE, 0, 0, productCode);
        return result == ERROR_SUCCESS ? new string(productCode).TrimEnd('\0') : null;
    }

    private static async Task<int> RunMsiexecAsync(string arguments)
    {
        using var process = Process.Start(CreateStartInfo(MsiexecPath, arguments))
            ?? throw new SuccessorAppInstallException("Windows Installer could not be started.");
        await process.WaitForExitAsync();
        return process.ExitCode;
    }

    /// <summary>
    /// Starts the uninstall once this process has ended. The process outlives its last managed code by a
    /// second or more, and Windows Installer asks for a restart when it finds the app still running. So a
    /// small PowerShell process waits for the exit; Windows Installer has no option to wait itself.
    /// </summary>
    private static void StartUninstallAfterExit(string productCode)
    {
        var powerShell = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
        var startInfo = CreateStartInfo(
            powerShell,
            "-NoProfile -NonInteractive -Command \""
            + $"Wait-Process -Id {Environment.ProcessId} -Timeout 60 -ErrorAction SilentlyContinue; "
            + $"& '{MsiexecPath}' /x '{productCode}' /passive /norestart\"");
        startInfo.CreateNoWindow = true;
        using var waiter = Process.Start(startInfo);
    }

    private static ProcessStartInfo CreateStartInfo(string fileName, string arguments) =>
        new(fileName, arguments)
        {
            UseShellExecute = false,
            // Not this app's folder, which a child process would otherwise keep in use while it is removed.
            WorkingDirectory = Environment.SystemDirectory
        };

    private void TryDelete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception ex)
        {
            _appLogger.Warning($"Could not delete the installer download folder: {ex.Message}");
        }
    }

    [DllImport("msi.dll", EntryPoint = "MsiEnumRelatedProductsW", CharSet = CharSet.Unicode, ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern int MsiEnumRelatedProducts(
        string upgradeCode, int reserved, int productIndex, [Out] char[] productCode);
    #endregion
}
