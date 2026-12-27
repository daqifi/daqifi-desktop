using Daqifi.Desktop.UpdateVersion;

namespace Daqifi.Desktop.Test.UpdateVersion;

/// <summary>Temporary: runs the real switch on the CI machine. Not for main.</summary>
[TestClass]
public class SwitchOnThisPcTests
{
    [TestMethod]
    public async Task Switch_InstallsNewAppAndStartsRemoval()
    {
        var installer = new SuccessorAppInstaller();
        Assert.IsFalse(installer.IsInstalled);

        await installer.InstallAsync();

        Assert.IsTrue(installer.IsInstalled);
        installer.RemoveThisAppAndOpenSuccessor(false);
    }
}
