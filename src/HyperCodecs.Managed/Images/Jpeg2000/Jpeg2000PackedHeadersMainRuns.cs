// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Parses Nppm runs in the order tile-parts occur in the codestream.</summary>
/// <param name="segments">The ordered PPM payloads, excluding their segment indices.</param>
internal ref struct Jpeg2000PackedHeadersMainRuns(ReadOnlySpan<Jpeg2000PackedHeadersFragment> segments)
{
    /// <summary>The PPM payload ranges that have not been consumed.</summary>
    private ReadOnlySpan<Jpeg2000PackedHeadersFragment> _segments = segments;

    /// <summary>The bytes consumed within the current marker payload.</summary>
    private int _used;

    /// <summary>Gets whether the main header declared PPM.</summary>
    internal readonly bool UsesPackedHeaders { get; } = !segments.IsEmpty;

    /// <summary>Requires one complete PPM run for each tile-part and no additional runs.</summary>
    /// <exception cref="InvalidDataException">Packed main headers remain after indexing every tile-part.</exception>
    internal readonly void ValidateEnd()
    {
        if (!_segments.IsEmpty)
        {
            throw new InvalidDataException("Extra JPEG 2000 PPM packet header data after the last tile-part.");
        }
    }

    /// <summary>Assigns the next Nppm run to its tile-part, splitting at input marker boundaries.</summary>
    /// <param name="source">The complete codestream backing the PPM payloads.</param>
    /// <param name="fragments">The table of packet headers after excluding Nppm fields.</param>
    /// <param name="token">Cancels reading header ranges.</param>
    /// <returns>The one-based index to the first fragment for this tile-part.</returns>
    /// <exception cref="InvalidDataException">The PPM run is truncated.</exception>
    internal int Read(ReadOnlySpan<byte> source, scoped ref Jpeg2000LayerBuffer<Jpeg2000PackedHeadersFragment> fragments, CancellationToken token)
    {
        var length = ReadLength(source);
        var chain = default(Jpeg2000PackedHeadersChain);
        while (length != 0)
        {
            token.ThrowIfCancellationRequested();
            if (_segments.IsEmpty)
            {
                throw new InvalidDataException("Truncated JPEG 2000 PPM packet header run.");
            }

            var current = _segments[0];
            var count = (int)Math.Min(length, (uint)(current.Length - _used));
            chain = Jpeg2000PackedHeaders.Append(ref fragments, chain, new(current.Offset + _used, count, 0, 0));
            Advance(count);
            length -= (uint)count;
        }

        return chain.Start;
    }

    /// <summary>Reads the four-byte length of the next tile-part's packet headers.</summary>
    /// <param name="source">The source codestream backing the marker.</param>
    /// <returns>The announced length in bytes.</returns>
    /// <exception cref="InvalidDataException">No complete Nppm remains for this tile-part.</exception>
    private uint ReadLength(ReadOnlySpan<byte> source)
    {
        if (_segments.IsEmpty || _segments[0].Length - _used < sizeof(uint))
        {
            throw new InvalidDataException("Missing JPEG 2000 PPM tile-part header length.");
        }

        var length = BinaryPrimitives.ReadUInt32BigEndian(source[(_segments[0].Offset + _used)..]);
        Advance(sizeof(uint));
        return length;
    }

    /// <summary>Consumes the specified bytes and advances after the current marker ends.</summary>
    /// <param name="count">The number of bytes consumed in the current marker.</param>
    private void Advance(int count)
    {
        _used += count;
        if (_segments[0].Length != _used)
        {
            return;
        }

        _used = 0;
        _segments = _segments[1..];
    }
}
