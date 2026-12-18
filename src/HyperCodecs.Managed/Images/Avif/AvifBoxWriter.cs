// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Avif;

/// <summary>Writes small ISO base media boxes into one contiguous AVIF output.</summary>
/// <param name="destination">The span reserved for the whole file.</param>
internal ref struct AvifBoxWriter(Span<byte> destination)
{
    /// <summary>The complete AVIF output buffer.</summary>
    private readonly Span<byte> _destination = destination;

    /// <summary>The next file offset.</summary>
    private int _offset;

    /// <summary>Gets the number of bytes written in the file.</summary>
    internal readonly int Length => _offset;

    /// <summary>Reserves the box size field and writes its four-character type.</summary>
    /// <param name="type">The four ASCII box type bytes.</param>
    /// <returns>The start offset of the box.</returns>
    internal int Begin(ReadOnlySpan<byte> type)
    {
        var start = _offset;
        _offset += sizeof(uint);
        Write(type);
        return start;
    }

    /// <summary>Patches a completed box's size.</summary>
    /// <param name="start">The offset returned by <see cref="Begin"/>.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly void End(int start) => SetUInt32(start, (uint)(_offset - start));

    /// <summary>Writes one unsigned byte.</summary>
    /// <param name="value">The byte to write.</param>
    internal void Byte(byte value)
    {
        _destination[_offset] = value;
        _offset++;
    }

    /// <summary>Writes a big-endian 16-bit value.</summary>
    /// <param name="value">The value to write.</param>
    internal void UInt16(ushort value)
    {
        BinaryPrimitives.WriteUInt16BigEndian(_destination[_offset..], value);
        _offset += sizeof(ushort);
    }

    /// <summary>Writes a big-endian 32-bit value.</summary>
    /// <param name="value">The value to write.</param>
    internal void UInt32(uint value)
    {
        SetUInt32(_offset, value);
        _offset += sizeof(uint);
    }

    /// <summary>Patches a previously reserved 32-bit field.</summary>
    /// <param name="offset">The absolute field offset.</param>
    /// <param name="value">The replacement value.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal readonly void SetUInt32(int offset, uint value) => BinaryPrimitives.WriteUInt32BigEndian(_destination[offset..], value);

    /// <summary>Copies bytes at the current write position.</summary>
    /// <param name="data">The bytes to append.</param>
    internal void Write(scoped ReadOnlySpan<byte> data)
    {
        data.CopyTo(_destination[_offset..]);
        _offset += data.Length;
    }

    /// <summary>Writes a field of reserved zero bytes.</summary>
    /// <param name="length">The number of zero bytes.</param>
    internal void Zero(int length)
    {
        _destination.Slice(_offset, length).Clear();
        _offset += length;
    }
}
