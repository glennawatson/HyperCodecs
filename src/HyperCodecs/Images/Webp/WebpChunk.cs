// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Webp;

/// <summary>A validated chunk range in a WebP RIFF file.</summary>
/// <param name="Type">The four-character code interpreted as a little-endian value.</param>
/// <param name="Offset">The payload offset.</param>
/// <param name="Length">The payload length before padding.</param>
internal readonly record struct WebpChunk(uint Type, int Offset, int Length)
{
    /// <summary>The extended canvas header four-character code.</summary>
    internal const uint Extended = 0x58385056U;

    /// <summary>The lossless bitstream four-character code.</summary>
    internal const uint Lossless = 0x4C385056U;

    /// <summary>The lossy bitstream four-character code.</summary>
    internal const uint Lossy = 0x20385056U;

    /// <summary>The animation header four-character code.</summary>
    internal const uint Animation = 0x4D494E41U;

    /// <summary>The animation frame four-character code.</summary>
    internal const uint Frame = 0x464D4E41U;

    /// <summary>The separate alpha bitstream four-character code.</summary>
    internal const uint Alpha = 0x48504C41U;

    /// <summary>The four-character code and payload length prefix.</summary>
    internal const int HeaderBytes = sizeof(uint) * 2;

    /// <summary>Reads a header and validates its payload and alignment within the parent chunk.</summary>
    /// <param name="data">The complete parent data, sliced at its ending boundary.</param>
    /// <param name="position">The chunk start, updated to the next chunk.</param>
    /// <returns>The readable chunk range.</returns>
    /// <exception cref="InvalidDataException">The chunk header or payload is truncated.</exception>
    internal static WebpChunk Read(ReadOnlySpan<byte> data, ref int position)
    {
        var remaining = data.Length - position;
        if (remaining < HeaderBytes)
        {
            throw new InvalidDataException("Truncated WebP chunk header.");
        }

        var header = data[position..];
        var type = BinaryPrimitives.ReadUInt32LittleEndian(header);
        var length = BinaryPrimitives.ReadUInt32LittleEndian(header[sizeof(uint)..]);
        if (length > (uint)(remaining - HeaderBytes))
        {
            throw new InvalidDataException("WebP chunk exceeds its parent.");
        }

        var payload = position + HeaderBytes;
        position = Advance(data, payload + (int)length, (int)length);
        return new(type, payload, (int)length);
    }

    /// <summary>Gets the bounded payload bytes.</summary>
    /// <param name="data">The complete input.</param>
    /// <returns>The payload bytes.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal ReadOnlySpan<byte> Payload(ReadOnlySpan<byte> data) => data.Slice(Offset, Length);

    /// <summary>Moves over a required zero padding byte after an odd-sized payload.</summary>
    /// <param name="data">The parent bytes.</param>
    /// <param name="end">The end of the payload.</param>
    /// <param name="length">The payload length.</param>
    /// <returns>The next aligned chunk offset.</returns>
    /// <exception cref="InvalidDataException">The required padding byte is missing or nonzero.</exception>
    private static int Advance(ReadOnlySpan<byte> data, int end, int length)
    {
        if ((length & 1) == 0)
        {
            return end;
        }

        if (end == data.Length || data[end] != 0)
        {
            throw new InvalidDataException("Missing WebP RIFF padding.");
        }

        return end + 1;
    }
}
