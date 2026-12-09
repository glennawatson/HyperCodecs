// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Tga;

namespace HyperCodecs.Images.Tiff;

/// <summary>Writes compact TIFF raster rows using TIFF 6.0 sections 3 through 6, 16 and 18.</summary>
internal static class TiffNativeRows
{
    /// <summary>Selects the packed layout while retaining the rendered colour and opacity.</summary>
    /// <param name="layout">The validated page layout.</param>
    /// <returns>The matching packed output format.</returns>
    /// <exception cref="NotSupportedException">The page requires a separate colour or JPEG decoder.</exception>
    internal static TiffRasterFormat SelectFormat(scoped in TiffPageLayout layout)
    {
        if (layout.Coding.Compression == TiffCompression.Jpeg)
        {
            throw new NotSupportedException("Use TIFF RGBA decoding for JPEG-compressed pages.");
        }

        var samples = layout.Samples;
        if (samples.IsBilevel)
        {
            return TiffRasterFormat.Bilevel1;
        }

        var opaque = samples.Photo switch
        {
            TiffPhotometric.WhiteIsZero or TiffPhotometric.BlackIsZero => TiffRasterFormat.Gray8,
            TiffPhotometric.RedGreenBlue or TiffPhotometric.Palette or TiffPhotometric.Separated => TiffRasterFormat.RedGreenBlue24,
            _ => throw new NotSupportedException("Use TIFF RGBA decoding for this photometric interpretation."),
        };
        return samples.Alpha < 0 ? opaque : TiffRasterFormat.BlueGreenRedAlpha32;
    }

    /// <summary>Gets the sample count of a byte-aligned packed pixel.</summary>
    /// <param name="format">The packed output layout, or null for red-green-blue-alpha.</param>
    /// <returns>The bytes per pixel.</returns>
    internal static int BytesPerPixel(TiffRasterFormat? format) => format switch
    {
        TiffRasterFormat.Gray8 => 1,
        TiffRasterFormat.RedGreenBlue24 => TiffRedGreenBlue8.Components,
        _ => ImageSize.PixelBytes,
    };

    /// <summary>Checks whether decoded bytes can be copied as a block, with at most a channel or polarity change.</summary>
    /// <param name="samples">The stored sample layout.</param>
    /// <param name="format">The packed output layout, or null for red-green-blue-alpha.</param>
    /// <returns>Whether the sample and raster buffer sizes and ordering agree.</returns>
    internal static bool CanTransfer(TiffSampleLayout samples, TiffRasterFormat? format)
    {
        if (samples is not { Format: TiffSampleLayout.UnsignedInteger, Bits: TiffSampleLayout.ByteBits, Planar: false })
        {
            return false;
        }

        return format switch
        {
            TiffRasterFormat.Gray8 => samples.Samples == 1,
            TiffRasterFormat.RedGreenBlue24 => samples is { Photo: TiffPhotometric.RedGreenBlue, Samples: TiffRedGreenBlue8.Components },
            _ => samples is { Photo: TiffPhotometric.RedGreenBlue, Samples: ImageSize.PixelBytes, Alpha: TiffRedGreenBlue8.Components, Associated: false },
        };
    }

    /// <summary>Transfers byte-aligned samples, optionally normalizing polarity or channel byte order.</summary>
    /// <param name="source">The decoded samples.</param>
    /// <param name="output">The packed raster, possibly the same span as the input.</param>
    /// <param name="samples">The stored sample layout.</param>
    /// <param name="format">The packed format, or null for red-green-blue-alpha.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    internal static void Transfer(ReadOnlySpan<byte> source, Span<byte> output, TiffSampleLayout samples, TiffRasterFormat? format, CancellationToken cancellationToken)
    {
        if (format == TiffRasterFormat.BlueGreenRedAlpha32)
        {
            SwapRedBlue(source, output, cancellationToken);
        }
        else if (samples.Photo == TiffPhotometric.WhiteIsZero)
        {
            PackedByteRows.CopyInverted(source, output, cancellationToken);
        }
        else if (!source.Overlaps(output))
        {
            source.CopyTo(output);
        }
    }

    /// <summary>Converts a visible TIFF row when its stored sample layout differs from the packed output.</summary>
    /// <param name="data">The independently decoded segment planes.</param>
    /// <param name="layout">The numerical layout and optional palette.</param>
    /// <param name="planeBytes">The spacing between plane starts.</param>
    /// <param name="rowOffset">The start of the row in a plane.</param>
    /// <param name="output">The packed output row.</param>
    /// <param name="raster">The selected raster format and sample conversion.</param>
    /// <param name="cancellationToken">Cancels conversion of a copied row.</param>
    internal static void Write(ReadOnlySpan<byte> data, TiffPageLayout layout, int planeBytes, int rowOffset, Span<byte> output, TiffRasterOutput raster, CancellationToken cancellationToken)
    {
        var samples = layout.Samples;
        if (CanTransfer(samples, raster.Format))
        {
            Transfer(data.Slice(rowOffset, output.Length), output, samples, raster.Format, cancellationToken);
            return;
        }

        switch (raster.Format)
        {
            case TiffRasterFormat.Gray8:
            {
                var invert = samples.Photo == TiffPhotometric.WhiteIsZero;
                if (samples is { Samples: 1, Bits: TiffSampleLayout.ShortBits, Format: TiffSampleLayout.UnsignedInteger })
                {
                    WriteGray16(data[rowOffset..], output, samples.LittleEndian, invert, raster.Conversion);
                }
                else
                {
                    WriteGray(new(data, samples, planeBytes, rowOffset, raster.Conversion), output, invert);
                }

                return;
            }

            case TiffRasterFormat.RedGreenBlue24:
            {
                if (TiffCyanMagentaYellowBlack8.CanWrite(samples))
                {
                    TiffCyanMagentaYellowBlack8.Write(data[rowOffset..], output, raster.Conversion);
                }
                else
                {
                    TiffColorRows.WriteRedGreenBlue(new(data, samples, planeBytes, rowOffset, raster.Conversion), samples, layout.Palette, output);
                }

                return;
            }

            default:
            {
                TiffColorRows.Write(data, layout, planeBytes, rowOffset, output, raster.Conversion);
                TgaBlueGreenRed.SwapRedBlue(output, output);
                return;
            }
        }
    }

    /// <summary>Swaps channel order in vector-friendly chunks so long strips stay cancellable.</summary>
    /// <param name="source">The red-green-blue-alpha bytes.</param>
    /// <param name="destination">The packed blue-green-red-alpha destination, which may be the same span.</param>
    /// <param name="cancellationToken">Cancels the channel swap.</param>
    private static void SwapRedBlue(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        const int BlockBytes = 16_384;
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(source.Length, BlockBytes);
            TgaBlueGreenRed.SwapRedBlue(source[..length], destination[..length]);
            source = source[length..];
            destination = destination[length..];
        }
    }

    /// <summary>Scales grayscale samples to bytes and normalizes white-is-zero data.</summary>
    /// <param name="reader">The input row's numerical sample reader.</param>
    /// <param name="output">The packed grayscale row.</param>
    /// <param name="invert">Whether zero in the TIFF means white.</param>
    private static void WriteGray(TiffSampleReader reader, Span<byte> output, bool invert)
    {
        var mask = invert ? byte.MaxValue : 0;
        for (var x = 0; x < output.Length; x++)
        {
            output[x] = (byte)(reader.Channel(x, 0) ^ mask);
        }
    }

    /// <summary>Chooses one vector conversion for the entire 16-bit grayscale row.</summary>
    /// <param name="source">The packed grayscale samples.</param>
    /// <param name="output">The visible Gray8 row.</param>
    /// <param name="littleEndian">Whether the words store the low byte first.</param>
    /// <param name="invert">Whether zero means white.</param>
    /// <param name="conversion">The sample conversion rule.</param>
    private static void WriteGray16(ReadOnlySpan<byte> source, Span<byte> output, bool littleEndian, bool invert, TiffRasterConversion conversion)
    {
        if (conversion == TiffRasterConversion.Truncate)
        {
            TiffGray16.WriteHighBytes(source, output, littleEndian, invert);
        }
        else
        {
            TiffGray16.Write(source, output, littleEndian, invert);
        }
    }
}
