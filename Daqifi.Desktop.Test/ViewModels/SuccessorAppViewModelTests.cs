using Daqifi.Desktop.UpdateVersion;
using Daqifi.Desktop.ViewModels;
using Moq;

namespace Daqifi.Desktop.Test.ViewModels;

[TestClass]
public class SuccessorAppViewModelTests
{
    private Mock<ISuccessorAppInstaller> _installer = null!;
    private string? _blocker;
    private bool _confirmed;
    private bool _exited;
    private string _confirmation = "";
    private SuccessorAppViewModel _viewModel = null!;

    [TestInitialize]
    public void Setup()
    {
        _installer = new Mock<ISuccessorAppInstaller>();
        _blocker = null;
        _confirmed = true;
        _exited = false;
        _viewModel = new SuccessorAppViewModel(
            _installer.Object,
            () => _blocker,
            (_, message) =>
            {
                _confirmation = message;
                return Task.FromResult(_confirmed);
            },
            action =>
            {
                _exited = true;
                action();
            });
    }

    [TestMethod]
    public async Task Switch_Confirmed_InstallsThenRemovesThisApp()
    {
        // Act
        await _viewModel.SwitchCommand.ExecuteAsync(null);

        // Assert
        VerifyInstalls(Times.Once());
        AssertHandedOver(true);
    }

    [TestMethod]
    public async Task Switch_NewAppAlreadyInstalled_SkipsInstall()
    {
        // Arrange
        _installer.Setup(i => i.IsInstalled).Returns(true);

        // Act
        await _viewModel.SwitchCommand.ExecuteAsync(null);

        // Assert
        VerifyInstalls(Times.Never());
        AssertHandedOver(true);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task Switch_NewAppOnlyForThisAccount_WarnsAndNeverInstalls(bool confirmed)
    {
        // Arrange
        _installer.Setup(i => i.IsInstalledForCurrentUserOnly).Returns(true);
        _confirmed = confirmed;

        // Act
        await _viewModel.SwitchCommand.ExecuteAsync(null);

        // Assert
        StringAssert.Contains(_confirmation, "only for your Windows account");
        StringAssert.Contains(_confirmation, "Other people");
        VerifyInstalls(Times.Never());
        AssertHandedOver(confirmed, allowCurrentUserCopy: true);
    }

    [TestMethod]
    public async Task Switch_NotConfirmed_DoesNothing()
    {
        // Arrange
        _confirmed = false;

        // Act
        await _viewModel.SwitchCommand.ExecuteAsync(null);

        // Assert
        VerifyInstalls(Times.Never());
        AssertHandedOver(false);
        Assert.AreEqual(SuccessorAppViewModel.END_OF_SUPPORT_MESSAGE, _viewModel.Message);
    }

    [TestMethod]
    public async Task Switch_WhileBusy_ExplainsAndDoesNotInstall()
    {
        // Arrange
        _blocker = "Stop logging";

        // Act
        await _viewModel.SwitchCommand.ExecuteAsync(null);

        // Assert
        VerifyInstalls(Times.Never());
        AssertHandedOver(false);
        StringAssert.Contains(_viewModel.Message, "Stop logging");
    }

    [TestMethod]
    public async Task Switch_LoggingStartsDuringInstall_StaysOpen()
    {
        // Arrange
        _installer.Setup(i => i.InstallAsync(It.IsAny<IProgress<int>?>(), It.IsAny<CancellationToken>()))
            .Callback(() => _blocker = "Stop logging")
            .Returns(Task.CompletedTask);

        // Act
        await _viewModel.SwitchCommand.ExecuteAsync(null);

        // Assert
        AssertHandedOver(false);
        StringAssert.Contains(_viewModel.Message, "is installed");
    }

    [TestMethod]
    public async Task Switch_InstallFails_KeepsThisAppAndShowsReason()
    {
        // Arrange
        _installer.Setup(i => i.InstallAsync(It.IsAny<IProgress<int>?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new SuccessorAppInstallException("The installation was cancelled."));

        // Act
        await _viewModel.SwitchCommand.ExecuteAsync(null);

        // Assert
        AssertHandedOver(false);
        StringAssert.Contains(_viewModel.Message, "The installation was cancelled.");
        Assert.IsTrue(_viewModel.SwitchCommand.CanExecute(null), "The user should be able to retry.");
    }

    [TestMethod]
    public async Task Switch_UnexpectedFailure_KeepsThisApp()
    {
        // Arrange
        _installer.Setup(i => i.InstallAsync(It.IsAny<IProgress<int>?>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("boom"));

        // Act
        await _viewModel.SwitchCommand.ExecuteAsync(null);

        // Assert
        AssertHandedOver(false);
        Assert.AreNotEqual(SuccessorAppViewModel.END_OF_SUPPORT_MESSAGE, _viewModel.Message);
    }

    [TestMethod]
    [DataRow(40, "40%")]
    [DataRow(100, "Installing")]
    public async Task Switch_WhileInstalling_ShowsProgress(int percent, string expected)
    {
        // Arrange
        var shown = false;
        _installer.Setup(i => i.InstallAsync(It.IsAny<IProgress<int>?>(), It.IsAny<CancellationToken>()))
            .Returns(async (IProgress<int>? progress, CancellationToken _) =>
            {
                // Report repeatedly, as a download does. Without a UI thread to queue on, the first report can
                // land before the command counts as running, and the view model ignores it as a late one.
                for (var attempt = 0; attempt < 200 && !shown; attempt++)
                {
                    progress!.Report(percent);
                    await Task.Delay(10, CancellationToken.None);
                    shown = _viewModel.Message.Contains(expected, StringComparison.Ordinal);
                }
            });

        // Act
        await _viewModel.SwitchCommand.ExecuteAsync(null);

        // Assert
        Assert.IsTrue(shown);
    }

    private void VerifyInstalls(Times times) =>
        _installer.Verify(i => i.InstallAsync(It.IsAny<IProgress<int>?>(), It.IsAny<CancellationToken>()), times);

    private void AssertHandedOver(bool expected, bool allowCurrentUserCopy = false)
    {
        Assert.AreEqual(expected, _exited);
        _installer.Verify(
            i => i.RemoveThisAppAndOpenSuccessor(allowCurrentUserCopy), expected ? Times.Once() : Times.Never());
        _installer.Verify(i => i.RemoveThisAppAndOpenSuccessor(!allowCurrentUserCopy), Times.Never());
    }
}
