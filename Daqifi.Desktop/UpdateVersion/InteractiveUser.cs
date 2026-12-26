using System.Runtime.InteropServices;
using System.Security.Principal;

namespace Daqifi.Desktop.UpdateVersion;

/// <summary>
/// Compares the account this process runs as with the person signed in at the screen. They differ when a
/// standard user starts the app and an administrator approves the UAC prompt with their own account.
/// </summary>
internal static class InteractiveUser
{
    #region Constants
    private const int WTS_CURRENT_SESSION = -1;
    private const int WTS_USER_NAME = 5;
    private const int WTS_DOMAIN_NAME = 7;
    #endregion

    #region Public Methods
    /// <summary>
    /// <c>true</c> when this process runs as the signed-in person. <c>false</c> when it does not, or when
    /// either account is unknown.
    /// </summary>
    public static bool IsCurrentProcessUser()
    {
        using var identity = WindowsIdentity.GetCurrent();
        return IsSameAccount(identity.Name, QuerySession(WTS_DOMAIN_NAME), QuerySession(WTS_USER_NAME));
    }

    /// <summary>Compares a <c>DOMAIN\user</c> name with the two parts Windows gives for a session.</summary>
    /// <param name="processAccount">The account of the process, as <c>DOMAIN\user</c>.</param>
    /// <param name="sessionDomain">The domain or PC name of the signed-in person.</param>
    /// <param name="sessionUser">The user name of the signed-in person.</param>
    internal static bool IsSameAccount(string? processAccount, string? sessionDomain, string? sessionUser) =>
        !string.IsNullOrEmpty(sessionDomain)
        && !string.IsNullOrEmpty(sessionUser)
        && string.Equals(processAccount, $@"{sessionDomain}\{sessionUser}", StringComparison.OrdinalIgnoreCase);
    #endregion

    #region Private Methods
    private static string? QuerySession(int infoClass)
    {
        if (!WTSQuerySessionInformation(IntPtr.Zero, WTS_CURRENT_SESSION, infoClass, out var buffer, out _))
        {
            return null;
        }

        try
        {
            return Marshal.PtrToStringUni(buffer);
        }
        finally
        {
            WTSFreeMemory(buffer);
        }
    }

    [DllImport("wtsapi32.dll", EntryPoint = "WTSQuerySessionInformationW", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool WTSQuerySessionInformation(
        IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytesReturned);

    [DllImport("wtsapi32.dll", ExactSpelling = true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    private static extern void WTSFreeMemory(IntPtr memory);
    #endregion
}
