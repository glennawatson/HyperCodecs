// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.EmfPlus;

/// <summary>A world-space rectangle with exclusive right and bottom edges.</summary>
/// <param name="Left">The first horizontal coordinate.</param>
/// <param name="Top">The first vertical coordinate.</param>
/// <param name="Right">The horizontal coordinate after the rectangle.</param>
/// <param name="Bottom">The vertical coordinate after the rectangle.</param>
internal readonly record struct EmfPlusRectangle(float Left, float Top, float Right, float Bottom)
{
    /// <summary>The size of a compressed rectangle with four signed 16-bit values.</summary>
    internal const int CompressedBytes = sizeof(short) * CoordinateCount;

    /// <summary>The size of a rectangle with four single-precision values.</summary>
    internal const int FloatBytes = sizeof(float) * CoordinateCount;

    /// <summary>The four rectangle coordinates.</summary>
    private const int CoordinateCount = 4;

    /// <summary>Gets a value indicating whether either dimension is nonpositive.</summary>
    internal bool IsEmpty => Left >= Right || Top >= Bottom;

    /// <summary>Reads an EmfPlusRect or EmfPlusRectF from a validated record slice.</summary>
    /// <param name="data">The rectangle payload.</param>
    /// <param name="compressed">Whether the coordinates are signed integers.</param>
    /// <returns>The world-space rectangle.</returns>
    /// <exception cref="InvalidDataException">The rectangle has non-finite coordinates.</exception>
    internal static EmfPlusRectangle Read(ReadOnlySpan<byte> data, bool compressed)
    {
        var width = compressed ? sizeof(short) : sizeof(float);
        var left = ReadCoordinate(data, compressed);
        var top = ReadCoordinate(data[width..], compressed);
        var right = left + ReadCoordinate(data[(width + width)..], compressed);
        var bottom = top + ReadCoordinate(data[(width + width + width)..], compressed);
        if (!float.IsFinite(left) || !float.IsFinite(top) || !float.IsFinite(right) || !float.IsFinite(bottom))
        {
            throw new InvalidDataException("The EMF+ rectangle coordinates are not finite.");
        }

        return new(left, top, right, bottom);
    }

    /// <summary>Tests a point against the half-open rectangle.</summary>
    /// <param name="x">The horizontal coordinate.</param>
    /// <param name="y">The vertical coordinate.</param>
    /// <returns>Whether the rectangle contains the point.</returns>
    internal bool Contains(float x, float y) => x >= Left && x < Right && y >= Top && y < Bottom;

    /// <summary>Tests a point against the inscribed ellipse.</summary>
    /// <param name="x">The horizontal coordinate.</param>
    /// <param name="y">The vertical coordinate.</param>
    /// <returns>Whether the point is inside the ellipse.</returns>
    internal bool ContainsInEllipse(float x, float y)
    {
        const float diameterFactor = 2;
        var horizontal = (diameterFactor * ((x - Left) / (Right - Left))) - 1;
        var vertical = (diameterFactor * ((y - Top) / (Bottom - Top))) - 1;
        return (horizontal * horizontal) + (vertical * vertical) <= 1;
    }

    /// <summary>Reads one signed integer or floating-point coordinate.</summary>
    /// <param name="data">The payload at the coordinate offset.</param>
    /// <param name="compressed">Whether the coordinate is signed 16-bit.</param>
    /// <returns>The coordinate value.</returns>
    private static float ReadCoordinate(ReadOnlySpan<byte> data, bool compressed) =>
        compressed ? BinaryPrimitives.ReadInt16LittleEndian(data) : BinaryPrimitives.ReadSingleLittleEndian(data);
}
