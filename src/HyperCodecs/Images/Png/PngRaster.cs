// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>Describes top-down input rows and the sample layout written to PNG.</summary>
/// <param name="Header">The encoded image layout.</param>
/// <param name="Stride">The input byte distance between consecutive rows.</param>
/// <param name="Layout">The input sample order.</param>
/// <param name="SourcePixelBytes">The number of bytes in an input pixel.</param>
internal readonly record struct PngRaster(PngHeader Header, int Stride, PngInputLayout Layout, int SourcePixelBytes)
{
    /// <summary>Gets the number of source bytes before any row padding.</summary>
    internal int SourceRowBytes => Header.Size.Width * SourcePixelBytes;

    /// <summary>Gets a value indicating whether the input samples need to be reordered or converted.</summary>
    internal bool RequiresConversion => Header.Depth < PngHeader.ByteBits || (Header.Depth == PngHeader.WideDepth && BitConverter.IsLittleEndian)
        || Layout is PngInputLayout.PremultipliedBlueGreenRedAlpha8 or PngInputLayout.BlueGreenRedUnused8;

    /// <summary>Describes a validated packed RGBA8 raster.</summary>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="interlaced">Whether to use Adam7.</param>
    /// <returns>The packed input and output layouts.</returns>
    internal static PngRaster PackedRedGreenBlueAlpha(ImageSize size, bool interlaced) =>
        new(new(size, PngHeader.ByteBits, PngHeader.RedGreenBlueAlpha, interlaced), size.Width * ImageSize.PixelBytes, PngInputLayout.RedGreenBlueAlpha8, ImageSize.PixelBytes);

    /// <summary>Validates the input row geometry and selects the PNG colour type (2003 specification, §11.2.2).</summary>
    /// <param name="pixels">The input samples with optional padding between rows.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="stride">The input byte distance between consecutive rows.</param>
    /// <param name="layout">The input sample order.</param>
    /// <param name="interlaced">Whether to use Adam7.</param>
    /// <returns>The validated input and output layouts.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The input layout, dimensions, row stride, or span length is invalid.</exception>
    internal static PngRaster Validate(ReadOnlySpan<byte> pixels, ImageSize size, int stride, PngInputLayout layout, bool interlaced)
    {
        var color = layout switch
        {
            PngInputLayout.Gray8 => PngHeader.Gray,
            PngInputLayout.GrayAlpha8 => PngHeader.GrayAlpha,
            PngInputLayout.RedGreenBlue24 or PngInputLayout.BlueGreenRedUnused8 => PngHeader.RedGreenBlue,
            PngInputLayout.RedGreenBlueAlpha8 or PngInputLayout.PremultipliedBlueGreenRedAlpha8 => PngHeader.RedGreenBlueAlpha,
            _ => throw new ArgumentOutOfRangeException(nameof(layout), layout, "Unknown PNG input layout."),
        };

        var header = new PngHeader(size, PngHeader.ByteBits, color, interlaced);
        var sourcePixelBytes = layout == PngInputLayout.BlueGreenRedUnused8 ? ImageSize.PixelBytes : header.Channels;
        ValidateRows(pixels.Length, size, stride, sourcePixelBytes, nameof(pixels));
        return new(header, stride, layout, sourcePixelBytes);
    }

    /// <summary>Validates a native-word raster and chooses the 16-bit PNG colour type.</summary>
    /// <param name="samples">The word count of the input span.</param>
    /// <param name="size">The dimensions in pixels.</param>
    /// <param name="stride">The distance between row starts in words.</param>
    /// <param name="layout">The native sample order.</param>
    /// <param name="interlaced">Whether to use Adam7.</param>
    /// <returns>The validated input and output layouts, with stride measured in bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The layout or row geometry is invalid.</exception>
    internal static PngRaster ValidateWords(int samples, ImageSize size, int stride, Png16BitLayout layout, bool interlaced)
    {
        var color = layout switch
        {
            Png16BitLayout.Gray => PngHeader.Gray,
            Png16BitLayout.GrayAlpha => PngHeader.GrayAlpha,
            Png16BitLayout.RedGreenBlue => PngHeader.RedGreenBlue,
            Png16BitLayout.RedGreenBlueAlpha => PngHeader.RedGreenBlueAlpha,
            _ => throw new ArgumentOutOfRangeException(nameof(layout), layout, "Unknown 16-bit PNG layout."),
        };

        const int MaximumWords = int.MaxValue / sizeof(ushort);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(samples, MaximumWords);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(stride, MaximumWords);
        var header = new PngHeader(size, PngHeader.WideDepth, color, interlaced);
        ValidateRows(samples, size, stride, header.Channels, nameof(samples));
        return new(header, stride * sizeof(ushort), PngInputLayout.Gray8, header.FilterStride);
    }

    /// <summary>Validates one byte per grayscale sample or palette index.</summary>
    /// <param name="samples">The input bytes, with optional padding between rows.</param>
    /// <param name="header">The packed grayscale or indexed output layout.</param>
    /// <param name="stride">The distance between row starts in bytes.</param>
    /// <param name="maximum">The largest allowed sample or palette index.</param>
    /// <param name="parameterName">The caller's argument name.</param>
    /// <param name="cancellationToken">Cancels validation before any output is written.</param>
    /// <returns>The validated input and output layouts.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row geometry or a sample value is invalid.</exception>
    internal static PngRaster ValidateSingleChannel(ReadOnlySpan<byte> samples, PngHeader header, int stride, byte maximum, string parameterName, CancellationToken cancellationToken)
    {
        var size = header.Size;
        ValidateRows(samples.Length, size, stride, 1, parameterName);
        if (maximum != byte.MaxValue)
        {
            for (var row = 0; row < size.Height; row++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (samples.Slice(row * stride, size.Width).ContainsAnyExceptInRange((byte)0, maximum))
                {
                    throw new ArgumentOutOfRangeException(parameterName, "An input sample exceeds the selected bit depth or palette.");
                }
            }
        }

        return new(header, stride, PngInputLayout.Gray8, 1);
    }

    /// <summary>Validates the row geometry in the input span's units.</summary>
    /// <param name="length">The available sample count.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="stride">The sample distance between rows.</param>
    /// <param name="pixelLength">The samples in each input pixel.</param>
    /// <param name="parameterName">The input span's argument name.</param>
    private static void ValidateRows(int length, ImageSize size, int stride, int pixelLength, string parameterName)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        var rowLength = (long)size.Width * pixelLength;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rowLength, int.MaxValue, nameof(size));
        ArgumentOutOfRangeException.ThrowIfLessThan(stride, (int)rowLength);
        ArgumentOutOfRangeException.ThrowIfLessThan(length, ((long)(size.Height - 1) * stride) + rowLength, parameterName);
    }
}
