// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.ScreenVideo;

/// <summary>Reads the bytes of a Screen Video packet in order, refusing to run past its end.</summary>
/// <param name="data">The packet.</param>
/// <param name="position">The first byte to read.</param>
internal ref struct ScreenVideoReader(ReadOnlySpan<byte> data, int position)
{
    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The packet.</summary>
    private readonly ReadOnlySpan<byte> _data = data;

    /// <summary>The next byte to read.</summary>
    private int _position = position;

    /// <summary>Reads a 16-bit number stored high byte first, the size field of a block.</summary>
    /// <returns>The number.</returns>
    /// <exception cref="InvalidDataException">The packet ends first.</exception>
    internal ushort ReadSize()
    {
        var bytes = Take(sizeof(ushort));
        return (ushort)((bytes[0] << ByteBits) | bytes[1]);
    }

    /// <summary>Takes the next bytes.</summary>
    /// <param name="count">The number of bytes.</param>
    /// <returns>The bytes, still in the packet.</returns>
    /// <exception cref="InvalidDataException">The packet ends first.</exception>
    internal ReadOnlySpan<byte> Take(int count)
    {
        if (count > _data.Length - _position)
        {
            throw new InvalidDataException("A Screen Video block runs past the end of its packet.");
        }

        var bytes = _data.Slice(_position, count);
        _position += count;
        return bytes;
    }
}
