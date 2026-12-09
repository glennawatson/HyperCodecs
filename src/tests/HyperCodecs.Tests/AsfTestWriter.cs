// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Writes the little-endian fields of an ASF file into a byte array.</summary>
internal sealed class AsfTestWriter
{
    /// <summary>The bytes of an object identifier and size, which an object's size counts.</summary>
    private const int ObjectHeaderLength = 24;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits in a word.</summary>
    private const int WordBits = 16;

    /// <summary>The bits in a double word.</summary>
    private const int DoubleWordBits = 32;

    /// <summary>The bytes written so far.</summary>
    private readonly MemoryStream _bytes = new();

    /// <summary>Gets the number of bytes written.</summary>
    internal int Length => (int)_bytes.Length;

    /// <summary>Writes an object: an identifier, a size that counts the identifier and size, and the body.</summary>
    /// <param name="identifier">The object identifier.</param>
    /// <param name="body">The bytes after the size.</param>
    /// <returns>The object's bytes.</returns>
    internal static byte[] Object(Guid identifier, byte[] body) => new AsfTestWriter().ObjectHeader(identifier, body.Length + ObjectHeaderLength).Bytes(body).ToArray();

    /// <summary>Writes an object's identifier and a size.</summary>
    /// <param name="identifier">The object identifier.</param>
    /// <param name="size">The size to claim.</param>
    /// <returns>This writer.</returns>
    internal AsfTestWriter ObjectHeader(Guid identifier, long size) => Bytes(identifier.ToByteArray(false)).AppendQuadWord((ulong)size);

    /// <summary>Writes a byte.</summary>
    /// <param name="value">The value.</param>
    /// <returns>This writer.</returns>
    internal AsfTestWriter AppendByte(int value)
    {
        _bytes.WriteByte((byte)value);
        return this;
    }

    /// <summary>Writes a little-endian word.</summary>
    /// <param name="value">The value.</param>
    /// <returns>This writer.</returns>
    internal AsfTestWriter AppendWord(int value) => AppendByte(value).AppendByte(value >> ByteBits);

    /// <summary>Writes a little-endian double word.</summary>
    /// <param name="value">The value.</param>
    /// <returns>This writer.</returns>
    internal AsfTestWriter AppendDoubleWord(uint value) => AppendWord((int)(value & ushort.MaxValue)).AppendWord((int)(value >> WordBits));

    /// <summary>Writes a little-endian quad word.</summary>
    /// <param name="value">The value.</param>
    /// <returns>This writer.</returns>
    internal AsfTestWriter AppendQuadWord(ulong value) => AppendDoubleWord((uint)(value & uint.MaxValue)).AppendDoubleWord((uint)(value >> DoubleWordBits));

    /// <summary>Writes bytes.</summary>
    /// <param name="values">The bytes.</param>
    /// <returns>This writer.</returns>
    internal AsfTestWriter Bytes(byte[] values)
    {
        _bytes.Write(values);
        return this;
    }

    /// <summary>Writes zero bytes.</summary>
    /// <param name="count">The number of bytes.</param>
    /// <returns>This writer.</returns>
    internal AsfTestWriter Zeros(int count) => Bytes(new byte[count]);

    /// <summary>Gets the bytes written.</summary>
    /// <returns>A copy of the bytes.</returns>
    internal byte[] ToArray() => _bytes.ToArray();
}
