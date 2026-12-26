using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Daqifi.Desktop.Common.Loggers;
using Daqifi.Desktop.UpdateVersion;
using System.Diagnostics;

namespace Daqifi.Desktop.ViewModels;

/// <summary>
/// The end-of-support banner: tells the user that a new app replaced DAQiFi Desktop, and switches this
/// PC to it on request.
/// </summary>
public partial class SuccessorAppViewModel : ObservableObject
{
    #region Constants
    /// <summary>What the banner says until the user starts the switch.</summary>
    public const string END_OF_SUPPORT_MESSAGE =
        "DAQiFi Desktop is no longer supported. The new DAQiFi app replaces it and can import your "
        + "sessions and profiles.";

    private const string CONFIRM_TITLE = "Switch to the new DAQiFi app?";

    private const string CONFIRM_MESSAGE =
        "This installs the new DAQiFi app for everyone on this PC, then closes and removes DAQiFi Desktop.\n\n"
        + "Your sessions, profiles and settings stay on this PC. To bring them into the new app, click the "
        + "bell in its title bar and choose Import.";

    private const string CONFIRM_CURRENT_USER_MESSAGE =
        "The new DAQiFi app is already installed, but only for your Windows account.\n\n"
        + "This closes DAQiFi Desktop, removes it for everyone on this PC and opens your new app. Other people "
        + "who use this PC will have to install the new app themselves.\n\n"
        + "To install it for everyone instead, choose Cancel, uninstall the new app in Windows Settings, then "
        + "click Switch again.\n\n"
        + "Your sessions, profiles and settings stay on this PC. To bring them into the new app, click the "
        + "bell in its title bar and choose Import.";
    #endregion

    #region Private Fields
    private readonly AppLogger _appLogger = AppLogger.Instance;
    private readonly ISuccessorAppInstaller _installer;
    private readonly Func<string?> _getBlocker;
    private readonly Func<string, string, Task<bool>> _confirm;
    private readonly Action<Action> _exitThen;

    [ObservableProperty]
    private string _message = END_OF_SUPPORT_MESSAGE;
    #endregion

    #region Constructor
    /// <summary>
    /// Initializes a new instance of <see cref="SuccessorAppViewModel"/>.
    /// </summary>
    /// <param name="installer">Installs the new app and removes this one.</param>
    /// <param name="getBlocker">
    /// Returns what the user must finish before this app may close (for example "Stop logging"), or
    /// <c>null</c> when it may close now.
    /// </param>
    /// <param name="confirm">Asks the user to confirm, given a title and a message.</param>
    /// <param name="exitThen">Closes this app and runs the given action as its last step.</param>
    public SuccessorAppViewModel(
        ISuccessorAppInstaller installer,
        Func<string?> getBlocker,
        Func<string, string, Task<bool>> confirm,
        Action<Action> exitThen)
    {
        _installer = installer;
        _getBlocker = getBlocker;
        _confirm = confirm;
        _exitThen = exitThen;
    }
    #endregion

    #region Commands
    /// <summary>Installs the new app if needed, then closes and removes this one.</summary>
    [RelayCommand]
    private async Task SwitchAsync()
    {
        try
        {
            // Windows Installer cannot add the whole-PC copy next to this account's own. Rather than remove a
            // working app to make room, use it, and ask first because other accounts lose DAQiFi Desktop.
            var useCurrentUserCopy = _installer.IsInstalledForCurrentUserOnly;

            if (IsBlocked(blocker => $"{blocker}, then switch to the new app.")
                || !await _confirm(
                    CONFIRM_TITLE, useCurrentUserCopy ? CONFIRM_CURRENT_USER_MESSAGE : CONFIRM_MESSAGE))
            {
                return;
            }

            if (!useCurrentUserCopy && !_installer.IsInstalled)
            {
                Message = "Downloading the new DAQiFi app…";
                await _installer.InstallAsync(new Progress<int>(ShowDownloadProgress));
            }

            // Checked again: the app stays usable during the download, so logging may have started.
            if (IsBlocked(blocker => $"The new DAQiFi app is installed. {blocker}, then click Switch again to finish."))
            {
                return;
            }

            _exitThen(() => _installer.RemoveThisAppAndOpenSuccessor(useCurrentUserCopy));
        }
        catch (SuccessorAppInstallException ex)
        {
            _appLogger.Error(ex, "Failed to install the new DAQiFi app");
            Message = $"{ex.Message} You can also download the new app yourself.";
        }
        catch (Exception ex)
        {
            _appLogger.Error(ex, "Failed to switch to the new DAQiFi app");
            Message = "The switch did not finish. You can download the new app yourself.";
        }
    }

    /// <summary>Opens the new app's download page in the browser.</summary>
    [RelayCommand]
    private void OpenDownloadPage()
    {
        try
        {
            using var browser = Process.Start(
                new ProcessStartInfo(SuccessorAppInstaller.DOWNLOAD_PAGE_URL) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            _appLogger.Error(ex, "Failed to open the new app's download page");
            Message = $"Download the new app from {SuccessorAppInstaller.DOWNLOAD_PAGE_URL}";
        }
    }
    #endregion

    #region Private Methods
    private bool IsBlocked(Func<string, string> describe)
    {
        if (_getBlocker() is not { } blocker)
        {
            return false;
        }

        Message = describe(blocker);
        return true;
    }

    private void ShowDownloadProgress(int percent)
    {
        // Progress reports are queued, so one can arrive after a failure has replaced the message.
        if (SwitchCommand.IsRunning)
        {
            Message = percent < 100
                ? $"Downloading the new DAQiFi app… {percent}%"
                : "Installing the new DAQiFi app…";
        }
    }
    #endregion
}
