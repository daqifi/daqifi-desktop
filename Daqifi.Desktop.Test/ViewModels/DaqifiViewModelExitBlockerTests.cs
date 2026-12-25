using Daqifi.Desktop.Device;
using Daqifi.Desktop.DialogService;
using Daqifi.Desktop.ViewModels;
using Moq;

namespace Daqifi.Desktop.Test.ViewModels;

/// <summary>
/// Covers <see cref="DaqifiViewModel.GetExitBlocker"/>, which keeps the switch to the new app from
/// closing this one while that would lose data or leave a device unusable.
/// </summary>
[TestClass]
public class DaqifiViewModelExitBlockerTests
{
    [TestMethod]
    public void GetExitBlocker_Idle_ReturnsNull()
    {
        // Arrange
        using var viewModel = CreateViewModel();

        // Act + Assert
        Assert.IsNull(viewModel.GetExitBlocker());
    }

    [TestMethod]
    public void GetExitBlocker_DeviceLoggingToSdCard_AsksToStopLogging()
    {
        // Arrange
        using var viewModel = CreateViewModel();
        var device = new Mock<IStreamingDevice>();
        device.Setup(d => d.IsLoggingToSdCard).Returns(true);
        viewModel.ConnectedDevices.Add(device.Object);

        // Act + Assert
        StringAssert.Contains(viewModel.GetExitBlocker(), "logging");
    }

    [TestMethod]
    public void GetExitBlocker_FirmwareUpdateRunning_AsksToWait()
    {
        // Arrange
        using var viewModel = CreateViewModel();
        viewModel.IsFirmwareUploading = true;

        // Act + Assert
        StringAssert.Contains(viewModel.GetExitBlocker(), "firmware update");
    }

    [TestMethod]
    public void GetExitBlocker_LoggedDataBusy_AsksToWait()
    {
        // Arrange
        using var viewModel = CreateViewModel();
        viewModel.IsLoggedDataBusy = true;

        // Act + Assert
        StringAssert.Contains(viewModel.GetExitBlocker(), "import");
    }

    private static DaqifiViewModel CreateViewModel() => new(new Mock<IDialogService>().Object);
}
