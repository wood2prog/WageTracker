namespace WageTracker.Application.Abstractions;

/// <summary>Checks that an image can go on a report. Implemented by Infrastructure.</summary>
public interface IImageValidator
{
    /// <summary>Whether the image can be decoded, so a damaged file is refused when it is chosen.</summary>
    bool IsReadable(byte[] image);
}
