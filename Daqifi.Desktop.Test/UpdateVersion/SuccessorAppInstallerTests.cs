using System.IO;
using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Daqifi.Desktop.UpdateVersion;

namespace Daqifi.Desktop.Test.UpdateVersion;

[TestClass]
public class SuccessorAppInstallerTests
{
    private const string X64_URL = "https://example.test/x64.msi";
    private const string ARM64_URL = "https://example.test/arm64.msi";

    private static readonly byte[] InstallerBytes = [1, 2, 3, 4];

    private readonly List<string> _msiexecCalls = [];
    private readonly List<string> _requestedUrls = [];
    private bool _isInstalled;
    private string? _msiPath;

    #region Install

    [TestMethod]
    [DataRow(Architecture.X64, X64_URL)]
    [DataRow(Architecture.Arm64, ARM64_URL)]
    public async Task InstallAsync_VerifiedDownload_InstallsForWholePcWithMatchingCpu(
        Architecture architecture, string expectedUrl)
    {
        // Arrange
        var sut = CreateSut(ReleaseJson(DigestOf(InstallerBytes)), architecture: architecture);

        // Act
        await sut.InstallAsync();

        // Assert
        CollectionAssert.Contains(_requestedUrls, expectedUrl);
        Assert.AreEqual(1, _msiexecCalls.Count);
        StringAssert.StartsWith(_msiexecCalls[0], "/i ");
        StringAssert.Contains(_msiexecCalls[0], "ALLUSERS=1");
        Assert.IsFalse(File.Exists(_msiPath), "The downloaded installer should be cleaned up.");
    }

    [TestMethod]
    public async Task InstallAsync_WhileInstalling_FileCannotBeReplaced()
    {
        // Arrange
        var couldWrite = true;
        var sut = CreateSut(ReleaseJson(DigestOf(InstallerBytes)), onInstall: path =>
        {
            CollectionAssert.AreEqual(InstallerBytes, ReadShared(path), "Windows Installer must be able to read it.");
            try
            {
                using var _ = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite);
            }
            catch (IOException)
            {
                couldWrite = false;
            }
        });

        // Act
        await sut.InstallAsync();

        // Assert
        Assert.IsFalse(couldWrite);
    }

    [TestMethod]
    public async Task InstallAsync_ReportsDownloadProgress()
    {
        // Arrange
        var reports = new List<int>();
        var sut = CreateSut(ReleaseJson(DigestOf(InstallerBytes)));

        // Act
        await sut.InstallAsync(new SynchronousProgress(reports.Add));

        // Assert
        Assert.AreEqual(100, reports[^1]);
    }

    #endregion

    #region Refusals and failures

    [TestMethod]
    public async Task InstallAsync_HashMismatch_NeverRunsInstaller()
    {
        // Arrange
        var sut = CreateSut(ReleaseJson(DigestOf([9, 9, 9])));

        // Act
        await Assert.ThrowsExactlyAsync<SuccessorAppInstallException>(() => sut.InstallAsync());

        // Assert
        Assert.AreEqual(0, _msiexecCalls.Count);
    }

    [TestMethod]
    [DataRow("{\"assets\":[]}")]
    [DataRow("{}")]
    [DataRow("{\"assets\":[{\"name\":\"DAQiFi-4.0.2-win-x64.msi\",\"browser_download_url\":\"" + X64_URL
             + "\",\"digest\":null}]}")]
    [DataRow("not json")]
    public async Task InstallAsync_NoVerifiableInstaller_NeverRunsInstaller(string releaseJson)
    {
        // Arrange
        var sut = CreateSut(releaseJson);

        // Act
        await Assert.ThrowsExactlyAsync<SuccessorAppInstallException>(() => sut.InstallAsync());

        // Assert
        Assert.AreEqual(0, _msiexecCalls.Count);
    }

    [TestMethod]
    public async Task InstallAsync_NetworkFailure_ThrowsUserFacingException()
    {
        // Arrange
        var sut = CreateSut(ReleaseJson(DigestOf(InstallerBytes)), HttpStatusCode.Forbidden);

        // Act + Assert
        await Assert.ThrowsExactlyAsync<SuccessorAppInstallException>(() => sut.InstallAsync());
    }

    [TestMethod]
    [DataRow(1602, true)]
    [DataRow(1603, true)]
    [DataRow(1618, true)]
    [DataRow(0, false)]
    public async Task InstallAsync_InstallerFailsOrAppIsMissing_Throws(int exitCode, bool appIsPresent)
    {
        // Arrange
        var sut = CreateSut(ReleaseJson(DigestOf(InstallerBytes)), exitCode: exitCode, installs: appIsPresent);

        // Act + Assert
        await Assert.ThrowsExactlyAsync<SuccessorAppInstallException>(() => sut.InstallAsync());
    }

    [TestMethod]
    [DataRow(3010)]
    [DataRow(1641)]
    public async Task InstallAsync_SucceededWithRestartPending_DoesNotThrow(int exitCode)
    {
        // Arrange
        var sut = CreateSut(ReleaseJson(DigestOf(InstallerBytes)), exitCode: exitCode);

        // Act
        await sut.InstallAsync();

        // Assert
        Assert.IsTrue(sut.IsInstalled);
    }

    #endregion

    #region Finding the installed app

    [TestMethod]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void FindInstalledApp_ReturnsTheLauncherOnlyWhenItExists(bool createLauncher, bool expectNull)
    {
        // Arrange
        var root = Path.Combine(Path.GetTempPath(), $"DAQiFi-test-{Guid.NewGuid():N}");
        var launcher = Path.Combine(root, "Daqifi.App", "DAQiFi.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(launcher)!);
        if (createLauncher)
        {
            File.WriteAllBytes(launcher, []);
        }

        try
        {
            // Act
            var found = SuccessorAppInstaller.FindInstalledApp(root);

            // Assert
            Assert.AreEqual(expectNull ? null : launcher, found);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [TestMethod]
    [DataRow("whole PC", null, false, "whole PC")]
    [DataRow("whole PC", "mine", false, "whole PC")]
    [DataRow("whole PC", "mine", true, "whole PC")]
    [DataRow(null, "mine", false, null)]
    [DataRow(null, "mine", true, "mine")]
    [DataRow(null, null, true, null)]
    public void FindSuccessor_UsesTheCurrentUsersCopyOnlyWhenAllowed(
        string? wholePcCopy, string? currentUserCopy, bool allowCurrentUserCopy, string? expected)
    {
        // Arrange
        var sut = new SuccessorAppInstaller(
            findInstalledApp: () => wholePcCopy,
            findCurrentUserApp: () => currentUserCopy,
            isInteractiveUser: () => true);

        // Act + Assert
        Assert.AreEqual(expected, sut.FindSuccessor(allowCurrentUserCopy));
        Assert.AreEqual(wholePcCopy != null, sut.IsInstalled);
        Assert.AreEqual(wholePcCopy == null && currentUserCopy != null, sut.IsInstalledForCurrentUserOnly);
    }

    [TestMethod]
    public async Task AnotherAccountApprovedUac_ItsCopyIsNeverUsed()
    {
        // Arrange: a standard user is signed in, and the administrator who approved UAC has their own copy.
        var isInteractiveUser = false;
        var sut = new SuccessorAppInstaller(
            new FakeGitHub(ReleaseJson(DigestOf(InstallerBytes)), HttpStatusCode.OK, _requestedUrls),
            Architecture.X64,
            _ => Task.FromResult(1603),
            findInstalledApp: () => null,
            findCurrentUserApp: () => "administrator's",
            isInteractiveUser: () => isInteractiveUser);

        // Act + Assert
        Assert.IsFalse(sut.IsInstalledForCurrentUserOnly);
        Assert.IsNull(sut.FindSuccessor(allowCurrentUserCopy: true));
        var failure = await Assert.ThrowsExactlyAsync<SuccessorAppInstallException>(() => sut.InstallAsync());
        StringAssert.Contains(failure.Message, "Uninstall it from that account");

        // The account is checked again at the hand-over, not remembered from the first question.
        isInteractiveUser = true;
        Assert.IsNotNull(sut.FindSuccessor(allowCurrentUserCopy: true));
        isInteractiveUser = false;
        Assert.IsNull(sut.FindSuccessor(allowCurrentUserCopy: true));
    }

    [TestMethod]
    [DataRow(@"PC\alice", "PC", "alice", true)]
    [DataRow(@"PC\Alice", "pc", "alice", true)]
    [DataRow(@"PC\bob", "PC", "alice", false)]
    [DataRow(@"DOMAIN\alice", "PC", "alice", false)]
    [DataRow(@"PC\alice", null, "alice", false)]
    [DataRow(@"PC\alice", "PC", "", false)]
    [DataRow(null, "PC", "alice", false)]
    public void IsSameAccount_NeedsBothNamesToMatch(
        string? processAccount, string? sessionDomain, string? sessionUser, bool expected)
    {
        // Act + Assert
        Assert.AreEqual(expected, InteractiveUser.IsSameAccount(processAccount, sessionDomain, sessionUser));
    }

    #endregion

    #region Helpers

    private SuccessorAppInstaller CreateSut(
        string releaseJson,
        HttpStatusCode statusCode = HttpStatusCode.OK,
        Architecture architecture = Architecture.X64,
        int exitCode = 0,
        bool installs = true,
        Action<string>? onInstall = null)
    {
        return new SuccessorAppInstaller(
            new FakeGitHub(releaseJson, statusCode, _requestedUrls),
            architecture,
            arguments =>
            {
                _msiexecCalls.Add(arguments);
                _msiPath = arguments.Split('"')[1];
                onInstall?.Invoke(_msiPath);
                _isInstalled = installs;
                return Task.FromResult(exitCode);
            },
            () => _isInstalled ? @"C:\Program Files\Daqifi.App\DAQiFi.exe" : null,
            () => null);
    }

    private static string DigestOf(byte[] content) => "sha256:" + Convert.ToHexStringLower(SHA256.HashData(content));

    private static string ReleaseJson(string digest) =>
        $$"""
        {"tag_name":"v4.0.2","assets":[
          {"name":"DAQiFi-4.0.2-linux-x64.AppImage","browser_download_url":"https://example.test/no","digest":"{{digest}}"},
          {"name":"DAQiFi-4.0.2-win-arm64.msi","browser_download_url":"{{ARM64_URL}}","digest":"{{digest}}"},
          {"name":"DAQiFi-4.0.2-win-x64.msi","browser_download_url":"{{X64_URL}}","digest":"{{digest}}"}]}
        """;

    private static byte[] ReadShared(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private sealed class SynchronousProgress(Action<int> report) : IProgress<int>
    {
        public void Report(int value) => report(value);
    }

    private sealed class FakeGitHub(string releaseJson, HttpStatusCode statusCode, List<string> requestedUrls)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            requestedUrls.Add(url);
            HttpContent content = url.StartsWith("https://api.github.com/", StringComparison.Ordinal)
                ? new StringContent(releaseJson)
                : new ByteArrayContent(InstallerBytes);
            return Task.FromResult(new HttpResponseMessage(statusCode) { Content = content });
        }
    }

    #endregion
}
