// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Psd;

/// <summary>Converts Photoshop samples to packed straight-alpha red-green-blue-alpha.</summary>
internal static class PsdPixels
{
    /// <summary>The complete indexed colour data size.</summary>
    internal const int PaletteLength = PaletteBlueOffset + PaletteEntries;

    /// <summary>The number of entries per palette plane.</summary>
    private const int PaletteEntries = byte.MaxValue + 1;

    /// <summary>The offset of the blue plane in the palette.</summary>
    private const int PaletteBlueOffset = PaletteEntries + PaletteEntries;

    /// <summary>The blue output byte offset.</summary>
    private const int BlueOffset = 2;

    /// <summary>The alpha output byte offset.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The shift for the first byte of the shuffled float.</summary>
    private const int FloatFirstShift = 24;

    /// <summary>The shift for the second byte of the shuffled float.</summary>
    private const int FloatSecondShift = 16;

    /// <summary>The shift for the third byte of the shuffled float.</summary>
    private const int FloatThirdShift = 8;

    /// <summary>The leading bit in each packed bitmap byte.</summary>
    private const int BitmapFirstBit = 0x80;

    /// <summary>Converts the planes to a packed top-down raster.</summary>
    /// <param name="planes">The decoded planes.</param>
    /// <param name="destination">The output buffer.</param>
    /// <param name="composite">The source pixel format.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Decode(in PsdPixelPlanes planes, Span<byte> destination, in PsdComposite composite, CancellationToken cancellationToken)
    {
        var rowBytes = composite.Header.RowBytes;
        var packedRowBytes = composite.Header.Size.Width * ImageSize.PixelBytes;
        for (var y = 0; y < composite.Header.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = planes.Slice(y * rowBytes, rowBytes);
            DecodeRow(row, destination.Slice(y * packedRowBytes, packedRowBytes), composite);
        }
    }

    /// <summary>Writes one straight-alpha red-green-blue-alpha pixel.</summary>
    /// <param name="destination">The four output pixel bytes.</param>
    /// <param name="red">The red sample.</param>
    /// <param name="green">The green sample.</param>
    /// <param name="blue">The blue sample.</param>
    /// <param name="alpha">The alpha sample.</param>
    internal static void Write(Span<byte> destination, byte red, byte green, byte blue, byte alpha)
    {
        destination[0] = red;
        destination[1] = green;
        destination[BlueOffset] = blue;
        destination[AlphaOffset] = alpha;
    }

    /// <summary>Converts one row using its colour layout.</summary>
    /// <param name="row">The corresponding rows from the component planes.</param>
    /// <param name="destination">The packed output row.</param>
    /// <param name="composite">The source pixel format.</param>
    private static void DecodeRow(in PsdPixelPlanes row, Span<byte> destination, in PsdComposite composite)
    {
        switch (composite.Header.Color)
        {
            case PsdColor.Bitmap:
            {
                DecodeBitmap(row.First, destination, composite.Header.Size.Width);
                break;
            }

            case PsdColor.Indexed:
            {
                DecodeIndexed(row.First, destination, composite.Palette.Span, composite.TransparentIndex);
                break;
            }

            case PsdColor.RedGreenBlue when composite.Header.Depth == PsdHeader.ByteDepth && !composite.HasAlpha:
            {
                PlanarRedGreenBlueAlpha8.Write(row.First, row.Second, row.Third, [], destination);
                break;
            }

            default:
            {
                DecodeSamples(row, destination, composite);
                break;
            }
        }
    }

    /// <summary>Expands a one-bit row, discarding unused trailing bits.</summary>
    /// <param name="source">The bitmap scanline bytes.</param>
    /// <param name="destination">The packed output row.</param>
    /// <param name="width">The number of pixels in the row.</param>
    private static void DecodeBitmap(ReadOnlySpan<byte> source, Span<byte> destination, int width)
    {
        for (var x = 0; x < width; x++)
        {
            var bit = BitmapFirstBit >> (x % PsdHeader.ByteDepth);
            var value = (source[x / PsdHeader.ByteDepth] & bit) == 0 ? byte.MaxValue : (byte)0;
            Write(destination[(x * ImageSize.PixelBytes)..], value, value, value, byte.MaxValue);
        }
    }

    /// <summary>Looks up the red-green-blue value and optional transparent index.</summary>
    /// <param name="source">The palette indices for the row.</param>
    /// <param name="destination">The packed output row.</param>
    /// <param name="palette">The three palette planes.</param>
    /// <param name="transparentIndex">The transparent entry, or -1.</param>
    private static void DecodeIndexed(ReadOnlySpan<byte> source, Span<byte> destination, ReadOnlySpan<byte> palette, int transparentIndex)
    {
        for (var x = 0; x < source.Length; x++)
        {
            var index = source[x];
            var alpha = index == transparentIndex ? (byte)0 : byte.MaxValue;
            Write(destination[(x * ImageSize.PixelBytes)..], palette[index], palette[PaletteEntries + index], palette[PaletteBlueOffset + index], alpha);
        }
    }

    /// <summary>Converts direct colour samples before quantization.</summary>
    /// <param name="row">The corresponding rows from the component planes.</param>
    /// <param name="destination">The packed output row.</param>
    /// <param name="composite">The source pixel format.</param>
    private static void DecodeSamples(in PsdPixelPlanes row, Span<byte> destination, in PsdComposite composite)
    {
        for (var x = 0; x < composite.Header.Size.Width; x++)
        {
            var pixel = destination[(x * ImageSize.PixelBytes)..];
            var first = Sample(row.First, x, composite);
            var alpha = composite.HasAlpha ? Sample(row.Alpha, x, composite) : 1;
            var matteAlpha = composite.WhiteMatte ? alpha : 1;
            if (row.Second.IsEmpty)
            {
                var gray = PsdColorMath.Quantize(PsdColorMath.Unmatte(first, matteAlpha, 1));
                Write(pixel, gray, gray, gray, PsdColorMath.Quantize(alpha));
                continue;
            }

            var second = Sample(row.Second, x, composite);
            var third = Sample(row.Third, x, composite);
            var fourth = row.Fourth.IsEmpty ? 1 : Sample(row.Fourth, x, composite);
            DecodeColor(pixel, composite.Header, new(first, second, third, fourth, alpha, matteAlpha));
        }
    }

    /// <summary>Converts one pixel including any inversions and unmatting.</summary>
    /// <param name="destination">The output pixel.</param>
    /// <param name="header">The source sample layout.</param>
    /// <param name="sample">The normalized Photoshop colour samples.</param>
    private static void DecodeColor(Span<byte> destination, in PsdHeader header, in PsdColorSample sample)
    {
        var (first, second, third, fourth, alpha, matteAlpha) = sample;
        var red = PsdColorMath.Unmatte(first, matteAlpha, 1);
        if (header.Color == PsdColor.Lab)
        {
            var neutral = PsdColorMath.LabNeutral(header.Depth);
            PsdColorMath.WriteLab(red, PsdColorMath.Unmatte(second, matteAlpha, neutral), PsdColorMath.Unmatte(third, matteAlpha, neutral), header.Depth, alpha, destination);
            return;
        }

        var green = PsdColorMath.Unmatte(second, matteAlpha, 1);
        var blue = PsdColorMath.Unmatte(third, matteAlpha, 1);
        var black = Math.Clamp(PsdColorMath.Unmatte(fourth, matteAlpha, 1), 0, 1);
        Write(destination, PsdColorMath.Quantize(red * black), PsdColorMath.Quantize(green * black), PsdColorMath.Quantize(blue * black), PsdColorMath.Quantize(alpha));
    }

    /// <summary>Reads a Photoshop sample as a normalized float.</summary>
    /// <param name="source">One component scanline.</param>
    /// <param name="x">The sample column.</param>
    /// <param name="composite">The source pixel format.</param>
    /// <returns>The unquantized sample.</returns>
    private static float Sample(ReadOnlySpan<byte> source, int x, in PsdComposite composite) => composite.Header.Depth switch
    {
        PsdHeader.ByteDepth => source[x] / (float)byte.MaxValue,
        PsdHeader.WordDepth => BinaryPrimitives.ReadUInt16BigEndian(source[(x * sizeof(ushort))..]) / (float)ushort.MaxValue,
        _ when composite.Shuffled => ReadShuffledFloat(source, x, composite.Header.Size.Width),
        _ => BinaryPrimitives.ReadSingleBigEndian(source[(x * sizeof(float))..]),
    };

    /// <summary>Assembles a float whose bytes are stored in four sections of the scanline.</summary>
    /// <param name="source">One float scanline after delta reversal.</param>
    /// <param name="x">The sample column.</param>
    /// <param name="width">The number of samples per scanline.</param>
    /// <returns>The floating-point sample.</returns>
    private static float ReadShuffledFloat(ReadOnlySpan<byte> source, int x, int width)
    {
        var row = source[x..];
        var third = width + width;
        var bits = (row[0] << FloatFirstShift) | (row[width] << FloatSecondShift) | (row[third] << FloatThirdShift) | row[third + width];
        return BitConverter.Int32BitsToSingle(bits);
    }
}
