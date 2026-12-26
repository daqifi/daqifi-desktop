namespace Daqifi.Desktop.UpdateVersion;

/// <summary>
/// The new DAQiFi app could not be installed. <see cref="Exception.Message"/> is written for the user.
/// </summary>
public class SuccessorAppInstallException : Exception
{
    /// <summary>Initializes a new instance with a general message.</summary>
    public SuccessorAppInstallException()
        : this("The new app could not be installed.")
    {
    }

    /// <summary>Initializes a new instance with a message suitable for the user.</summary>
    /// <param name="message">What went wrong, in the user's terms.</param>
    public SuccessorAppInstallException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message suitable for the user and its cause.</summary>
    /// <param name="message">What went wrong, in the user's terms.</param>
    /// <param name="innerException">The underlying failure, for the log.</param>
    public SuccessorAppInstallException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
