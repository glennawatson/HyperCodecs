// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Containers.Asf;

/// <summary>Reads little-endian fields from a packet, failing instead of reading past its end.</summary>
internal ref struct AsfByteCursor
{
    /// <summary>The length type that codes a field in one byte.</summary>
    private const int ByteType = 1;

    /// <summary>The length type that codes a field in two bytes.</summary>
    private const int WordType = 2;

    /// <summary>The bytes being read.</summary>
    private readonly ReadOnlySpan<byte> _data;

    /// <summary>Initializes a new instance of the <see cref="AsfByteCursor"/> struct.</summary>
    /// <param name="data">The bytes to read.</param>
    /// <param name="position">The place to start reading.</param>
    internal AsfByteCursor(ReadOnlySpan<byte> data, int position)
    {
        _data = data;
        Position = position;
    }

    /// <summary>Gets the place the next field is read from.</summary>
    internal int Position { get; private set; }

    /// <summary>Gets the bytes left.</summary>
    internal readonly int Remaining => _data.Length - Position;

    /// <summary>Takes bytes.</summary>
    /// <param name="count">The number of bytes.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="InvalidDataException">The packet holds fewer bytes.</exception>
    internal ReadOnlySpan<byte> Take(int count)
    {
        if ((uint)count > (uint)Remaining)
        {
            throw new InvalidDataException("An ASF data packet is cut short.");
        }

        var bytes = _data.Slice(Position, count);
        Position += count;
        return bytes;
    }

    /// <summary>Reads one byte.</summary>
    /// <returns>The byte.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte ReadByte() => Take(1)[0];

    /// <summary>Reads a field the packet codes as a byte, a word or a double word, or leaves out.</summary>
    /// <param name="lengthType">0 when the field is absent, 1 for a byte, 2 for a word, 3 for a double word.</param>
    /// <returns>The value, which is 0 for an absent field.</returns>
    internal uint ReadValue(int lengthType) => lengthType switch
    {
        0 => 0,
        ByteType => ReadByte(),
        WordType => BinaryPrimitives.ReadUInt16LittleEndian(Take(sizeof(ushort))),
        _ => BinaryPrimitives.ReadUInt32LittleEndian(Take(sizeof(uint))),
    };
}
