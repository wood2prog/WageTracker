using QuestPDF.Infrastructure;
using WageTracker.Application.Abstractions;

namespace WageTracker.Infrastructure.Reports;

/// <summary>Checks images with the same decoder the reports use.</summary>
public sealed class ImageValidator : IImageValidator
{
    public bool IsReadable(byte[] image) => CanDecode(image);

    internal static bool CanDecode(byte[] image)
    {
        try
        {
            using var decoded = Image.FromBinaryData(image);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
