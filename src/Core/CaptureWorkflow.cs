using System.Buffers.Binary;
using System.IO;

namespace JAMScreen2Prompt;

// Desktop coordinates in physical pixels. Old window-relative selections have no layout.
internal sealed record CaptureRegion(int X, int Y, int Width, int Height, string? DisplayLayout = null);

internal static class CaptureWorkflow
{
    internal const int MaximumBytes = 15_000_000;
    private const int MaximumPixels = 40_000_000;

    internal static async Task<byte[]?> SelectAsync(Func<Task<byte[]?>> select)
    {
        var png = await select();
        return png == null ? null : ValidatePng(png);
    }

    internal static byte[] LoadPng(string path)
    {
        using var input = File.OpenRead(path);
        if (input.Length is < 33 or > MaximumBytes) throw InvalidImage();
        var png = new byte[input.Length];
        input.ReadExactly(png);
        return ValidatePng(png);
    }

    // Bound allocations before the platform decoder checks the full stream.
    internal static byte[] ValidatePng(byte[] png)
    {
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82];
        if (png.Length is < 33 or > MaximumBytes || !png.AsSpan().StartsWith(signature)) throw InvalidImage();
        int width = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));
        int height = BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
        if (width is < 1 or > 32768 || height is < 1 or > 32768 || (long)width * height > MaximumPixels)
            throw InvalidImage();
        return png;
    }

    private static InvalidOperationException InvalidImage() =>
        new("Choose a valid PNG screenshot up to 15 MB and 40 megapixels.");
}
