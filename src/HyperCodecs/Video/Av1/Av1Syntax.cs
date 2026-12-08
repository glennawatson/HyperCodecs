// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Av1;

/// <summary>Validates structural bits at AV1 OBU and tile boundaries.</summary>
internal static class Av1Syntax
{
    /// <summary>Bits per byte in a serialized header.</summary>
    internal const int ByteBits = 8;

    /// <summary>Sentinel selecting a tool in each frame header.</summary>
    internal const int SelectPerFrame = 2;

    /// <summary>Checks for a field extending beyond the available header.</summary>
    /// <param name="bits">The raw bit stream.</param>
    /// <exception cref="InvalidDataException">The header is truncated.</exception>
    internal static void Check(scoped ref MostSignificantBitReader bits)
    {
        if (bits.IsOverrun)
        {
            throw new InvalidDataException("Truncated AV1 header.");
        }
    }

    /// <summary>Rejects a field that requires a decoding tool unavailable in the supported profile.</summary>
    /// <param name="bits">The raw bit stream after the field.</param>
    /// <param name="condition">True when the tool was signaled.</param>
    /// <param name="message">The unsupported feature.</param>
    /// <exception cref="InvalidDataException">The header is truncated.</exception>
    /// <exception cref="NotSupportedException">The stream uses the named tool.</exception>
    internal static void Reject(scoped ref MostSignificantBitReader bits, bool condition, string message)
    {
        if (!condition)
        {
            return;
        }

        Check(ref bits);
        throw new NotSupportedException(message);
    }

    /// <summary>Validates the terminal one bit and zero padding of an AV1 header OBU.</summary>
    /// <param name="bits">The stream positioned at the trailing fields.</param>
    /// <param name="cancellationToken">Cancels validation of padding.</param>
    /// <exception cref="InvalidDataException">The trailing bits are absent or invalid.</exception>
    internal static void Finish(scoped ref MostSignificantBitReader bits, CancellationToken cancellationToken)
    {
        if (!bits.ReadBit() || bits.IsOverrun)
        {
            throw new InvalidDataException("Invalid AV1 trailing bits.");
        }

        while (bits.BitsLeft > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (bits.Read((int)Math.Min(bits.BitsLeft, ByteBits)) != 0)
            {
                throw new InvalidDataException("AV1 header padding must be zero.");
            }
        }
    }

    /// <summary>Checks zero alignment and returns the byte position of the tile.</summary>
    /// <param name="bits">The uncompressed frame header bit stream.</param>
    /// <returns>The byte offset immediately after the header.</returns>
    /// <exception cref="InvalidDataException">The header or its alignment is invalid.</exception>
    internal static int AlignToTile(scoped ref MostSignificantBitReader bits)
    {
        var padding = (int)(-bits.BitPosition & (ByteBits - 1));
        if (bits.Read(padding) != 0 || bits.IsOverrun)
        {
            throw new InvalidDataException("Invalid AV1 frame header alignment.");
        }

        return (int)(bits.BitPosition / ByteBits);
    }
}
