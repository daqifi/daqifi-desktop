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
    void RemoveThisAppAndOpenSuccessor();
}
