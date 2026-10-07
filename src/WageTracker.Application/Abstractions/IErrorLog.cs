namespace WageTracker.Application.Abstractions;

/// <summary>Records unexpected errors, with their stack traces, so they can be looked at after the fact.</summary>
public interface IErrorLog
{
    /// <summary>Where the log is kept, to show the user.</summary>
    string Folder { get; }

    /// <summary>Records <paramref name="error"/>. Never throws: a failure to log is ignored.</summary>
    /// <param name="context">What was happening, for example "Unhandled UI error".</param>
    void Log(string context, Exception error);
}
