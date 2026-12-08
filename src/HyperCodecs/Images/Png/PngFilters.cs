// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Png;

/// <summary>Reverses the byte filters applied before PNG compression.</summary>
internal static class PngFilters
{
    /// <summary>The byte stride of a sixteen-bit RGB pixel.</summary>
    private const int RedGreenBlue48Bytes = 6;

    /// <summary>Reconstructs a scanline for filter method 0 in PNG (2003) section 9.2.</summary>
    /// <param name="filter">The filter byte.</param>
    /// <param name="row">The encoded scanline.</param>
    /// <param name="above">The previous reconstructed scanline, empty at the start of a pass.</param>
    /// <param name="stride">The byte distance to the previous pixel.</param>
    /// <exception cref="InvalidDataException">The filter byte is not defined.</exception>
    internal static void Undo(byte filter, Span<byte> row, ReadOnlySpan<byte> above, int stride)
    {
        switch (filter)
        {
            case 0:
            {
                break;
            }

            case PngWriteFilters.Sub:
            {
                Sub(row, stride, stride);
                break;
            }

            case PngWriteFilters.Up:
            {
                Up(row, above, Vector128.IsHardwareAccelerated);
                break;
            }

            case PngWriteFilters.Average:
            {
                Average(row, above, stride, 0);
                break;
            }

            case PngWriteFilters.Paeth:
            {
                Paeth(row, above, stride, 0);
                break;
            }

            default:
            {
                throw UnknownFilter();
            }
        }
    }

    /// <summary>Continues a filter that depends on reconstructed bytes to the left.</summary>
    /// <param name="filter">Sub, Average or Paeth.</param>
    /// <param name="row">The decoded prefix followed by the next encoded portion.</param>
    /// <param name="above">The previous output row, or empty.</param>
    /// <param name="stride">The distance between corresponding pixel bytes.</param>
    /// <param name="start">The first byte still encoded.</param>
    internal static void UndoFollowing(byte filter, Span<byte> row, ReadOnlySpan<byte> above, int stride, int start)
    {
        switch (filter)
        {
            case PngWriteFilters.Sub:
            {
                Sub(row, stride, Math.Max(stride, start));
                break;
            }

            case PngWriteFilters.Average:
            {
                Average(row, above, stride, start);
                break;
            }

            case PngWriteFilters.Paeth:
            {
                Paeth(row, above, stride, start);
                break;
            }

            default:
            {
                throw UnknownFilter();
            }
        }
    }

    /// <summary>Checks the predictor tag when the reconstructed samples are not needed.</summary>
    /// <param name="filter">The filter byte.</param>
    /// <exception cref="InvalidDataException">The filter byte is not defined.</exception>
    internal static void Validate(byte filter)
    {
        if (filter > PngWriteFilters.Paeth)
        {
            throw UnknownFilter();
        }
    }

    /// <summary>Adds the preceding row to a scanline modulo 256.</summary>
    /// <param name="row">The encoded scanline.</param>
    /// <param name="above">The previous scanline, or empty for the first row.</param>
    /// <param name="vectorize">Whether to use the vector loop.</param>
    internal static void Up(Span<byte> row, ReadOnlySpan<byte> above, bool vectorize)
    {
        if (!above.IsEmpty)
        {
            UpTo(row, above, row, vectorize);
        }
    }

    /// <summary>Adds the preceding row while writing to the same or an earlier output position.</summary>
    /// <param name="row">The filtered scanline.</param>
    /// <param name="above">The previous scanline.</param>
    /// <param name="target">The output scanline.</param>
    /// <param name="vectorize">Whether to use the vector loop.</param>
    internal static void UpTo(ReadOnlySpan<byte> row, ReadOnlySpan<byte> above, Span<byte> target, bool vectorize)
    {
        var index = 0;
        if (vectorize)
        {
            ref var source = ref MemoryMarshal.GetReference(row);
            ref var previous = ref MemoryMarshal.GetReference(above);
            ref var destination = ref MemoryMarshal.GetReference(target);
            for (; index <= above.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
            {
                var sum = Vector128.LoadUnsafe(ref source, (nuint)index) + Vector128.LoadUnsafe(ref previous, (nuint)index);
                sum.StoreUnsafe(ref destination, (nuint)index);
            }
        }

        for (; index < above.Length; index++)
        {
            target[index] = (byte)(row[index] + above[index]);
        }
    }

    /// <summary>Reconstructs the remaining bytes using the already decoded left neighbours.</summary>
    /// <param name="row">The encoded row with its preceding pixels reconstructed.</param>
    /// <param name="above">The previous reconstructed row.</param>
    /// <param name="stride">The distance between channel bytes of neighbouring pixels.</param>
    /// <param name="start">The first byte still to decode.</param>
    internal static void PaethTail(Span<byte> row, ReadOnlySpan<byte> above, int stride, int start)
    {
        for (var index = start; index < row.Length; index++)
        {
            var left = row[index - stride];
            var upper = above[index];
            var corner = above[index - stride];
            row[index] += upper == corner ? left : PngPaeth.Select(left, upper, corner);
        }
    }

    /// <summary>Adds the reconstructed byte for the previous pixel.</summary>
    /// <param name="row">The encoded scanline.</param>
    /// <param name="stride">The byte distance to the previous pixel.</param>
    /// <param name="start">The first byte with a left neighbour still to decode.</param>
    private static void Sub(Span<byte> row, int stride, int start)
    {
        for (var index = start; index < row.Length; index++)
        {
            row[index] += row[index - stride];
        }
    }

    /// <summary>Adds the floored mean of the left and above bytes.</summary>
    /// <param name="row">The encoded scanline.</param>
    /// <param name="above">The previous scanline, or empty for the first row.</param>
    /// <param name="stride">The byte distance to the previous pixel.</param>
    /// <param name="start">The first byte still to decode.</param>
    private static void Average(Span<byte> row, ReadOnlySpan<byte> above, int stride, int start)
    {
        if (above.IsEmpty)
        {
            for (var index = Math.Max(stride, start); index < row.Length; index++)
            {
                row[index] += (byte)(row[index - stride] >> 1);
            }

            return;
        }

        var firstPixelBytes = Math.Min(stride, row.Length);
        for (var index = start; index < firstPixelBytes; index++)
        {
            row[index] += (byte)(above[index] >> 1);
        }

        for (var index = Math.Max(stride, start); index < row.Length; index++)
        {
            row[index] += (byte)((row[index - stride] + above[index]) >> 1);
        }
    }

    /// <summary>Adds the nearest neighbour to the Paeth prediction.</summary>
    /// <param name="row">The encoded scanline.</param>
    /// <param name="above">The previous scanline, or empty for the first row.</param>
    /// <param name="stride">The byte distance to the previous pixel.</param>
    /// <param name="start">The first byte still encoded.</param>
    private static void Paeth(Span<byte> row, ReadOnlySpan<byte> above, int stride, int start)
    {
        if (above.IsEmpty)
        {
            Sub(row, stride, Math.Max(stride, start));
            return;
        }

        if (Vector128.IsHardwareAccelerated && row.Length % stride == 0 && start % stride == 0)
        {
            switch (stride)
            {
                case sizeof(ushort):
                {
                    PaethPixels(MemoryMarshal.Cast<byte, ushort>(row), MemoryMarshal.Cast<byte, ushort>(above), start / stride);
                    return;
                }

                case PngPaethRedGreenBlue24.PixelBytes:
                {
                    PngPaethRedGreenBlue24.Decode(row, above, start);
                    return;
                }

                case sizeof(uint):
                {
                    PaethPixels(MemoryMarshal.Cast<byte, uint>(row), MemoryMarshal.Cast<byte, uint>(above), start / stride);
                    return;
                }

                case RedGreenBlue48Bytes:
                {
                    PaethRedGreenBlue48(row, above, start);
                    return;
                }

                case sizeof(ulong):
                {
                    PaethPixels(MemoryMarshal.Cast<byte, ulong>(row), MemoryMarshal.Cast<byte, ulong>(above), start / stride);
                    return;
                }
            }
        }

        PaethScalar(row, above, stride, start);
    }

    /// <summary>Reconstructs the Paeth bytes not handled by a vector loop.</summary>
    /// <param name="row">The encoded scanline with its prefix already decoded.</param>
    /// <param name="above">The previous scanline.</param>
    /// <param name="stride">The byte distance to the previous pixel.</param>
    /// <param name="start">The first byte still encoded.</param>
    private static void PaethScalar(Span<byte> row, ReadOnlySpan<byte> above, int stride, int start)
    {
        var firstPixelBytes = Math.Min(stride, row.Length);
        for (var index = start; index < firstPixelBytes; index++)
        {
            row[index] += above[index];
        }

        PaethTail(row, above, stride, Math.Max(stride, start));
    }

    /// <summary>Reconstructs the independent byte lanes of each pixel together.</summary>
    /// <typeparam name="TPacked">A word carrying one pixel's bytes.</typeparam>
    /// <param name="row">The scanline packed as native words.</param>
    /// <param name="above">The reconstructed row above it.</param>
    /// <param name="start">The first pixel still encoded.</param>
    private static void PaethPixels<TPacked>(Span<TPacked> row, ReadOnlySpan<TPacked> above, int start)
        where TPacked : unmanaged
    {
        var left = start == 0 ? Vector128<short>.Zero : PixelLanes(row[start - 1]);
        var corner = start == 0 ? Vector128<short>.Zero : PixelLanes(above[start - 1]);
        for (var index = start; index < row.Length; index++)
        {
            var up = PixelLanes(above[index]);
            left = Reconstruct(PixelLanes(row[index]), left, up, corner);
            row[index] = Vector128.Narrow(left.AsUInt16(), Vector128<ushort>.Zero).As<byte, TPacked>().ToScalar();
            corner = up;
        }
    }

    /// <summary>Decodes six-byte pixels with overlapping loads and stores only the six reconstructed bytes.</summary>
    /// <param name="row">The six-byte pixels to reconstruct.</param>
    /// <param name="above">The reconstructed row above it.</param>
    /// <param name="start">The offset of the first pixel still encoded.</param>
    private static void PaethRedGreenBlue48(Span<byte> row, ReadOnlySpan<byte> above, int start)
    {
        var left = start == 0 ? Vector128<short>.Zero : PixelLanes(MemoryMarshal.Read<ulong>(row[(start - RedGreenBlue48Bytes)..]));
        var corner = start == 0 ? Vector128<short>.Zero : PixelLanes(MemoryMarshal.Read<ulong>(above[(start - RedGreenBlue48Bytes)..]));
        var offset = start;
        for (; offset <= row.Length - sizeof(ulong); offset += RedGreenBlue48Bytes)
        {
            var pixel = row[offset..];
            var up = PixelLanes(MemoryMarshal.Read<ulong>(above[offset..]));
            left = Reconstruct(PixelLanes(MemoryMarshal.Read<ulong>(pixel)), left, up, corner);
            var bytes = Vector128.Narrow(left.AsUInt16(), Vector128<ushort>.Zero);
            MemoryMarshal.Write(pixel, bytes.AsUInt32().ToScalar());
            MemoryMarshal.Write(pixel[sizeof(uint)..], bytes.AsUInt16().GetElement(sizeof(ushort)));
            corner = up;
        }

        if (offset == 0)
        {
            Up(row, above, vectorize: false);
        }
        else
        {
            PaethTail(row, above, RedGreenBlue48Bytes, offset);
        }
    }

    /// <summary>Adds the Paeth predictor modulo 256 while keeping lanes wide for the next iteration.</summary>
    /// <param name="encoded">The encoded residual bytes in widened lanes.</param>
    /// <param name="left">The widened left neighbours.</param>
    /// <param name="above">The widened upper neighbours.</param>
    /// <param name="corner">The widened upper-left neighbours.</param>
    /// <returns>The reconstructed pixel in widened lanes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> Reconstruct(Vector128<short> encoded, Vector128<short> left, Vector128<short> above, Vector128<short> corner) =>
        (encoded + PngPaeth.Select(left, above, corner)) & Vector128.Create((short)byte.MaxValue);

    /// <summary>Widens packed bytes so Paeth distances cannot overflow byte arithmetic.</summary>
    /// <typeparam name="TPacked">The native word type.</typeparam>
    /// <param name="pixel">A native word containing the pixel bytes.</param>
    /// <returns>The widened byte samples.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<short> PixelLanes<TPacked>(TPacked pixel)
        where TPacked : unmanaged => Vector128.WidenLower(Vector128.CreateScalar(pixel).AsByte()).AsInt16();

    /// <summary>Reports an undefined predictor tag in filter method zero.</summary>
    /// <returns>The format error.</returns>
    private static InvalidDataException UnknownFilter() => new("Unknown PNG scanline filter.");
}
