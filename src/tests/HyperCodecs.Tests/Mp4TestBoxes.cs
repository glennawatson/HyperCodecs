// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Text;

namespace HyperCodecs.Tests;

/// <summary>Writes the boxes of an ISO base media file from their parts.</summary>
internal static class Mp4TestBoxes
{
    /// <summary>The bytes of a box header.</summary>
    private const int HeaderSize = 8;

    /// <summary>Makes a box.</summary>
    /// <param name="type">The four character type.</param>
    /// <param name="parts">The parts of the content.</param>
    /// <returns>The box bytes.</returns>
    internal static byte[] Box(string type, params byte[][] parts)
    {
        var content = Join(parts);
        var bytes = new byte[HeaderSize + content.Length];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, (uint)bytes.Length);
        _ = Encoding.ASCII.GetBytes(type, bytes.AsSpan(sizeof(uint)));
        content.CopyTo(bytes, HeaderSize);
        return bytes;
    }

    /// <summary>Makes a full box, which starts with a version and flags.</summary>
    /// <param name="type">The four character type.</param>
    /// <param name="version">The version.</param>
    /// <param name="flags">The 24 bit flags.</param>
    /// <param name="parts">The parts of the content after the version and flags.</param>
    /// <returns>The box bytes.</returns>
    internal static byte[] FullBox(string type, int version, int flags, params byte[][] parts) =>
        Box(type, Number(((uint)version << 24) | (uint)flags), Join(parts));

    /// <summary>Reads the four character type of a box.</summary>
    /// <param name="box">The box bytes.</param>
    /// <returns>The type.</returns>
    internal static string TypeOf(byte[] box) => Encoding.ASCII.GetString(box, sizeof(uint), sizeof(uint));

    /// <summary>Joins byte arrays.</summary>
    /// <param name="parts">The parts.</param>
    /// <returns>The joined bytes.</returns>
    internal static byte[] Join(params byte[][] parts) => [.. parts.SelectMany(static part => part)];

    /// <summary>Writes numbers of four bytes.</summary>
    /// <param name="values">The numbers.</param>
    /// <returns>The bytes, most significant first.</returns>
    internal static byte[] Number(params uint[] values)
    {
        var bytes = new byte[values.Length * sizeof(uint)];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(index * sizeof(uint)), values[index]);
        }

        return bytes;
    }

    /// <summary>Writes numbers of four bytes that may be negative.</summary>
    /// <param name="values">The numbers.</param>
    /// <returns>The bytes, most significant first.</returns>
    internal static byte[] Signed(params int[] values) => Number([.. values.Select(static value => (uint)value)]);

    /// <summary>Writes numbers of two bytes.</summary>
    /// <param name="values">The numbers.</param>
    /// <returns>The bytes, most significant first.</returns>
    internal static byte[] Short(params int[] values)
    {
        var bytes = new byte[values.Length * sizeof(ushort)];
        for (var index = 0; index < values.Length; index++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(index * sizeof(ushort)), (ushort)values[index]);
        }

        return bytes;
    }

    /// <summary>Writes a number of eight bytes.</summary>
    /// <param name="value">The number.</param>
    /// <returns>The bytes, most significant first.</returns>
    internal static byte[] Long(long value)
    {
        var bytes = new byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(bytes, value);
        return bytes;
    }

    /// <summary>Makes zero bytes.</summary>
    /// <param name="count">The number of bytes.</param>
    /// <returns>The bytes.</returns>
    internal static byte[] Zeros(int count) => new byte[count];

    /// <summary>Writes the four characters of a type.</summary>
    /// <param name="type">The type.</param>
    /// <returns>The ASCII bytes.</returns>
    internal static byte[] Text(string type) => Encoding.ASCII.GetBytes(type);
}
