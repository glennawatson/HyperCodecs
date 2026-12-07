// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Avif;

/// <summary>Reads big-endian AVIF fields without crossing a box boundary.</summary>
/// <param name="source">The bounded contents of one box or extent table.</param>
internal ref struct AvifFields(ReadOnlySpan<byte> source)
{
    /// <summary>The unread bytes.</summary>
    private ReadOnlySpan<byte> _remaining = source;

    /// <summary>Gets the number of unread bytes.</summary>
    internal readonly int Length => _remaining.Length;

    /// <summary>Reads one byte.</summary>
    /// <returns>The byte value.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal byte Byte() => Take(sizeof(byte))[0];

    /// <summary>Reads a two-byte unsigned integer.</summary>
    /// <returns>The decoded number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ushort UInt16() => BinaryPrimitives.ReadUInt16BigEndian(Take(sizeof(ushort)));

    /// <summary>Reads a four-byte unsigned integer.</summary>
    /// <returns>The decoded number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal uint UInt32() => BinaryPrimitives.ReadUInt32BigEndian(Take(sizeof(uint)));

    /// <summary>Reads the version of a full box that has no flags.</summary>
    /// <returns>The version byte.</returns>
    /// <exception cref="InvalidDataException">The flags are not zero.</exception>
    internal byte ReadVersion()
    {
        var version = Byte();
        if (UInt16() != 0 || Byte() != 0)
        {
            throw new InvalidDataException("Invalid AVIF full box flags.");
        }

        return version;
    }

    /// <summary>Reads an ISO item-location integer of the declared byte width.</summary>
    /// <param name="width">Zero, four or eight bytes.</param>
    /// <returns>The decoded number, or zero for a missing field.</returns>
    /// <exception cref="InvalidDataException">The width is not supported by ISO item locations.</exception>
    internal ulong ReadVariable(int width) => width switch
    {
        0 => 0,
        sizeof(uint) => UInt32(),
        sizeof(ulong) => BinaryPrimitives.ReadUInt64BigEndian(Take(sizeof(ulong))),
        _ => throw new InvalidDataException("Invalid AVIF item location field width."),
    };

    /// <summary>Reads the given number of bytes.</summary>
    /// <param name="count">The number of consecutive bytes.</param>
    /// <returns>The bytes, without copying.</returns>
    /// <exception cref="InvalidDataException">The bytes run past the bounded input.</exception>
    internal ReadOnlySpan<byte> Take(int count)
    {
        if (count > _remaining.Length)
        {
            throw new InvalidDataException("Truncated AVIF field.");
        }

        var bytes = _remaining[..count];
        _remaining = _remaining[count..];
        return bytes;
    }
}
