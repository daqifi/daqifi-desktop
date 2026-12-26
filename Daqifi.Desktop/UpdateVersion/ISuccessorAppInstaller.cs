namespace Daqifi.Desktop.UpdateVersion;

/// <summary>
/// Moves this PC from DAQiFi Desktop to the app that replaced it
/// (<see href="https://github.com/daqifi/daqifi-app"/>).
/// </summary>
public interface ISuccessorAppInstaller
{
    /// <summary>
    /// <c>true</c> when the new app is already installed for everyone on this PC. A copy that one user
    /// installed for themselves does not count.
    /// </summary>
    bool IsInstalled { get; }

    /// <summary>
    /// <c>true</c> when the new app is installed for the person at the screen and not for everyone. It is
    /// <c>false</c> when another account approved the UAC prompt, because this process then sees that
    /// account's copy, which the person at the screen cannot open.
    /// Windows Installer cannot add the whole-PC copy next to it: it tries to repair this copy instead and
    /// fails with code 1603, so <see cref="InstallAsync"/> cannot succeed.
    /// </summary>
    bool IsInstalledForCurrentUserOnly { get; }

    /// <summary>
    /// Downloads, verifies and installs the latest stable release of the new app. DAQiFi Desktop is
    /// left untouched, so a failure leaves the user with a working app.
    /// </summary>
    /// <param name="downloadProgress">Receives the download progress, 0 to 100.</param>
    /// <param name="cancellationToken">Cancels the download.</param>
    /// <exception cref="SuccessorAppInstallException">
    /// The install did not finish. The message is suitable for showing to the user.
    /// </exception>
    Task InstallAsync(IProgress<int>? downloadProgress = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// Starts the uninstall of DAQiFi Desktop and opens the new app. Call it as the last step of this
    /// process, because the uninstall removes the files the process is running from. The data folder
    /// is not part of the uninstall; the new app imports from it.
    /// </summary>
    /// <param name="allowCurrentUserCopy">
    /// <c>true</c> when the user agreed to remove DAQiFi Desktop although the new app is installed only for
    /// their account. Otherwise nothing is removed unless the new app is installed for everyone.
    /// </param>
    void RemoveThisAppAndOpenSuccessor(bool allowCurrentUserCopy);
}
