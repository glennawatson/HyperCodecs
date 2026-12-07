// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Fits;

/// <summary>Reads and writes the exact sample bits defined in FITS section 5.</summary>
internal static class FitsSampleStorage
{
    /// <summary>The bounded copy length between cancellation checks, divisible by every sample width.</summary>
    internal const int BatchBytes = 32_768;

    /// <summary>Parses the BITPIX value.</summary>
    /// <param name="bitpix">The signed sample width in bits.</param>
    /// <returns>The exact FITS sample type.</returns>
    /// <exception cref="InvalidDataException">The BITPIX value is not defined by FITS.</exception>
    internal static FitsSampleType Parse(long bitpix) => bitpix switch
    {
        (int)FitsSampleType.UnsignedByte => FitsSampleType.UnsignedByte,
        (int)FitsSampleType.Int16 => FitsSampleType.Int16,
        (int)FitsSampleType.Int32 => FitsSampleType.Int32,
        (int)FitsSampleType.Int64 => FitsSampleType.Int64,
        (int)FitsSampleType.Single => FitsSampleType.Single,
        (int)FitsSampleType.Double => FitsSampleType.Double,
        _ => throw new InvalidDataException("The FITS BITPIX value is not recognised."),
    };

    /// <summary>Gets the sample type for the exact managed representation.</summary>
    /// <typeparam name="T">The managed type.</typeparam>
    /// <returns>The required FITS sample type.</returns>
    /// <exception cref="NotSupportedException">The type has no matching FITS sample representation.</exception>
    internal static FitsSampleType Of<T>()
        where T : unmanaged
    {
        if (typeof(T) == typeof(byte))
        {
            return FitsSampleType.UnsignedByte;
        }

        if (typeof(T) == typeof(short))
        {
            return FitsSampleType.Int16;
        }

        if (typeof(T) == typeof(int))
        {
            return FitsSampleType.Int32;
        }

        if (typeof(T) == typeof(long))
        {
            return FitsSampleType.Int64;
        }

        if (typeof(T) == typeof(float))
        {
            return FitsSampleType.Single;
        }

        return typeof(T) == typeof(double)
            ? FitsSampleType.Double
            : throw new NotSupportedException("FITS raw samples must use byte, short, int, long, float, or double.");
    }

    /// <summary>Gets the byte width of a stored sample.</summary>
    /// <param name="type">The BITPIX sample type.</param>
    /// <returns>The stored width in bytes.</returns>
    internal static int Width(FitsSampleType type)
    {
        const int BitsPerByte = 8;
        return Math.Abs((int)type) / BitsPerByte;
    }

    /// <summary>Checks if an integer BLANK value fits the exact storage type.</summary>
    /// <param name="type">The stored sample type.</param>
    /// <param name="blank">An integer null marker.</param>
    /// <returns>Whether the marker fits the storage type.</returns>
    internal static bool AllowsBlank(FitsSampleType type, long blank) => type switch
    {
        FitsSampleType.UnsignedByte => blank is >= byte.MinValue and <= byte.MaxValue,
        FitsSampleType.Int16 => blank is >= short.MinValue and <= short.MaxValue,
        FitsSampleType.Int32 => blank is >= int.MinValue and <= int.MaxValue,
        FitsSampleType.Int64 => true,
        _ => false,
    };

    /// <summary>Copies sample bits between native and FITS big-endian order.</summary>
    /// <param name="source">The source sample bytes.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="width">The number of bytes per sample.</param>
    internal static void Copy(ReadOnlySpan<byte> source, Span<byte> destination, int width)
    {
        // Bulk reversal uses SIMD without converting floating-point values, preserving NaN payloads.
        if (!BitConverter.IsLittleEndian || width == sizeof(byte))
        {
            source.CopyTo(destination);
            return;
        }

        switch (width)
        {
            case sizeof(ushort):
            {
                BinaryPrimitives.ReverseEndianness(MemoryMarshal.Cast<byte, ushort>(source), MemoryMarshal.Cast<byte, ushort>(destination));
                break;
            }

            case sizeof(uint):
            {
                BinaryPrimitives.ReverseEndianness(MemoryMarshal.Cast<byte, uint>(source), MemoryMarshal.Cast<byte, uint>(destination));
                break;
            }

            default:
            {
                BinaryPrimitives.ReverseEndianness(MemoryMarshal.Cast<byte, ulong>(source), MemoryMarshal.Cast<byte, ulong>(destination));
                break;
            }
        }
    }

    /// <summary>Fills a run using the vectorized span fill.</summary>
    /// <param name="destination">The output bytes for a whole sample run.</param>
    /// <param name="width">The byte width of a sample.</param>
    /// <param name="value">The unsigned sample bits.</param>
    /// <param name="swap">Whether the output order differs from the host order.</param>
    internal static void Fill(Span<byte> destination, int width, uint value, bool swap)
    {
        switch (width)
        {
            case sizeof(byte):
            {
                destination.Fill((byte)value);
                break;
            }

            case sizeof(short):
            {
                var sample = (ushort)value;
                MemoryMarshal.Cast<byte, ushort>(destination).Fill(swap ? BinaryPrimitives.ReverseEndianness(sample) : sample);
                break;
            }

            case sizeof(int):
            {
                MemoryMarshal.Cast<byte, uint>(destination).Fill(swap ? BinaryPrimitives.ReverseEndianness(value) : value);
                break;
            }

            default:
            {
                var sample = (ulong)value;
                MemoryMarshal.Cast<byte, ulong>(destination).Fill(swap ? BinaryPrimitives.ReverseEndianness(sample) : sample);
                break;
            }
        }
    }
}
