// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Decodes the finite integer or real coefficients of a referenced MCT array.</summary>
internal static class Jpeg2000DecorrelationArrays
{
    /// <summary>The number of bits preceding the element format in Imct.</summary>
    private const int FormatShift = Jpeg2000DecorrelationMarkers.ArrayIndexBits + 2;

    /// <summary>Reads the selected matrix or offset vector, validating its exact shape.</summary>
    /// <param name="main">The bounded main header.</param>
    /// <param name="tile">The bounded first tile-part header.</param>
    /// <param name="key">The array index and kind.</param>
    /// <param name="count">The expected number of coefficients.</param>
    /// <param name="buffer">Reusable storage for a fragmented array.</param>
    /// <param name="token">Cancels reading coefficients.</param>
    /// <returns>The validated view of the matrix or offset vector.</returns>
    /// <exception cref="InvalidDataException">The shape or parameter format is invalid.</exception>
    internal static Jpeg2000DecorrelationArray Read(
        ReadOnlySpan<byte> main,
        ReadOnlySpan<byte> tile,
        int key,
        int count,
        ref Jpeg2000LayerBuffer<byte> buffer,
        CancellationToken token)
    {
        const int MaximumFormat = 3;
        var data = Jpeg2000DecorrelationSeries.Read(main, tile, Jpeg2000DecorrelationMarkers.Array, key, ref buffer, out var identifier, token);
        var format = identifier >> FormatShift;
        if (format > MaximumFormat)
        {
            throw new InvalidDataException("The JPEG 2000 transform array uses a reserved element type.");
        }

        var width = format switch
        {
            0 => sizeof(short),
            MaximumFormat => sizeof(double),
            _ => sizeof(int),
        };
        if (data.Length != (long)count * width)
        {
            throw new InvalidDataException("The JPEG 2000 transform array length does not match the component collection.");
        }

        return new(data, width, format);
    }

    /// <summary>Reads one matrix or offset value in its signalled representation.</summary>
    /// <param name="data">The bytes beginning at this value.</param>
    /// <param name="format">The element format from Table A.33.</param>
    /// <returns>A finite matrix coefficient or offset.</returns>
    /// <exception cref="InvalidDataException">The floating-point value is nonfinite.</exception>
    internal static double ReadElement(ReadOnlySpan<byte> data, int format)
    {
        const int SinglePrecisionFormat = 2;
        var value = format switch
        {
            0 => BinaryPrimitives.ReadInt16BigEndian(data),
            1 => BinaryPrimitives.ReadInt32BigEndian(data),
            SinglePrecisionFormat => BinaryPrimitives.ReadSingleBigEndian(data),
            _ => BinaryPrimitives.ReadDoubleBigEndian(data),
        };
        return double.IsFinite(value) ? value : throw new InvalidDataException("A JPEG 2000 transform coefficient is not finite.");
    }
}
