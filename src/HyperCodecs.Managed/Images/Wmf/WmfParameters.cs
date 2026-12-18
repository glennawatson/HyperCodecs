// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Wmf;

/// <summary>Reads the fixed-width operands of WMF records.</summary>
internal static class WmfParameters
{
    /// <summary>The width of one point operand.</summary>
    internal const int PointBytes = sizeof(uint);

    /// <summary>The width of one rectangle operand.</summary>
    private const int RectangleBytes = sizeof(ulong);

    /// <summary>The third signed coordinate in a four-coordinate operand.</summary>
    private const int ThirdCoordinate = PointBytes;

    /// <summary>The fourth signed coordinate in a four-coordinate operand.</summary>
    private const int FourthCoordinate = ThirdCoordinate + sizeof(short);

    /// <summary>The alpha component for an opaque packed RGBA color.</summary>
    private const uint OpaqueAlpha = 0xFF00_0000;

    /// <summary>Rejects incomplete or extra operands in a fixed WMF record.</summary>
    /// <param name="data">The record payload.</param>
    /// <param name="length">The exact payload size.</param>
    /// <exception cref="InvalidDataException">The payload size differs from the expected size.</exception>
    internal static void RequireLength(ReadOnlySpan<byte> data, int length)
    {
        if (data.Length != length)
        {
            throw new InvalidDataException("A WMF record has an invalid operand length.");
        }
    }

    /// <summary>Reads the left-first coordinate order of a placeable frame.</summary>
    /// <param name="data">The frame followed by the remainder of the header.</param>
    /// <returns>The logical frame.</returns>
    internal static WmfBounds ReadFrame(ReadOnlySpan<byte> data) => new(
        BinaryPrimitives.ReadInt16LittleEndian(data),
        BinaryPrimitives.ReadInt16LittleEndian(data[sizeof(short)..]),
        BinaryPrimitives.ReadInt16LittleEndian(data[ThirdCoordinate..]),
        BinaryPrimitives.ReadInt16LittleEndian(data[FourthCoordinate..]));

    /// <summary>Reads the bottom-first coordinate order of a rectangle record.</summary>
    /// <param name="data">The record payload.</param>
    /// <returns>The logical rectangle.</returns>
    internal static WmfBounds ReadRectangle(ReadOnlySpan<byte> data)
    {
        RequireLength(data, RectangleBytes);
        var reversed = ReadFrame(data);
        return new(reversed.Bottom, reversed.Right, reversed.Top, reversed.Left);
    }

    /// <summary>Reads a point whose Y coordinate is stored first.</summary>
    /// <param name="data">The record payload.</param>
    /// <returns>The logical point.</returns>
    internal static WmfPoint ReadReversedPoint(ReadOnlySpan<byte> data)
    {
        RequireLength(data, PointBytes);
        var point = ReadPoint(data);
        return new(point.Y, point.X);
    }

    /// <summary>Writes adjacent height and width operands in WMF word order.</summary>
    /// <param name="destination">The extent operand storage.</param>
    /// <param name="size">The signed 16-bit extents.</param>
    internal static void WriteExtent(Span<byte> destination, ImageSize size)
    {
        BinaryPrimitives.WriteInt16LittleEndian(destination, (short)size.Height);
        BinaryPrimitives.WriteInt16LittleEndian(destination[sizeof(short)..], (short)size.Width);
    }

    /// <summary>Reads a point from a validated point array.</summary>
    /// <param name="data">The point bytes in X, Y order.</param>
    /// <returns>The logical point.</returns>
    internal static WmfPoint ReadPoint(ReadOnlySpan<byte> data) => new(
        BinaryPrimitives.ReadInt16LittleEndian(data),
        BinaryPrimitives.ReadInt16LittleEndian(data[sizeof(short)..]));

    /// <summary>Validates a counted array of points.</summary>
    /// <param name="data">The record payload.</param>
    /// <returns>The point bytes without their count word.</returns>
    /// <exception cref="InvalidDataException">The payload omits the count or does not hold the declared points.</exception>
    internal static ReadOnlySpan<byte> ReadPointArray(ReadOnlySpan<byte> data)
    {
        if (data.Length < sizeof(ushort))
        {
            throw new InvalidDataException("A WMF point array omits the point count.");
        }

        var count = BinaryPrimitives.ReadUInt16LittleEndian(data);
        var points = data[sizeof(ushort)..];
        RequireLength(points, count * PointBytes);
        return points;
    }

    /// <summary>Converts an RGB ColorRef to opaque RGBA8.</summary>
    /// <param name="data">The ColorRef followed by any remaining operands.</param>
    /// <returns>The packed RGBA color in little-endian channel order.</returns>
    /// <exception cref="InvalidDataException">The ColorRef has a nonzero reserved byte.</exception>
    internal static uint ReadColor(ReadOnlySpan<byte> data)
    {
        var color = BinaryPrimitives.ReadUInt32LittleEndian(data);
        if ((color & OpaqueAlpha) != 0)
        {
            throw new InvalidDataException("A WMF ColorRef has a nonzero reserved byte.");
        }

        return color | OpaqueAlpha;
    }

    /// <summary>Reads a color and the following Y-first point of a pixel record.</summary>
    /// <param name="data">The record payload.</param>
    /// <returns>The logical point of the pixel record.</returns>
    internal static WmfPoint ReadPixelPoint(ReadOnlySpan<byte> data)
    {
        RequireLength(data, sizeof(uint) + PointBytes);
        return ReadReversedPoint(data[sizeof(uint)..]);
    }

    /// <summary>Reads the only word in a record.</summary>
    /// <param name="data">The record payload.</param>
    /// <returns>The unsigned operand.</returns>
    internal static ushort ReadWord(ReadOnlySpan<byte> data)
    {
        RequireLength(data, sizeof(ushort));
        return BinaryPrimitives.ReadUInt16LittleEndian(data);
    }
}
