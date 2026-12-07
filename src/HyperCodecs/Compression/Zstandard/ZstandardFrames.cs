// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Compression.Zstandard;

/// <summary>Inflates sequences of independent Zstandard and skippable frames.</summary>
internal static class ZstandardFrames
{
    /// <summary>The Zstandard frame identifier.</summary>
    private const uint Magic = 0xFD2FB528;

    /// <summary>The mask that selects the common bits of skippable frame identifiers.</summary>
    private const uint SkipMask = 0xFFFFFFF0;

    /// <summary>The common bits of a skippable frame identifier.</summary>
    private const uint SkippableMagic = 0x184D2A50;

    /// <summary>The skip header size in bytes.</summary>
    private const int SkipHeaderLength = sizeof(uint) + sizeof(uint);

    /// <summary>Decodes a sequence of data frames into an exact destination and ignores skippable frames.</summary>
    /// <param name="source">The complete compressed data.</param>
    /// <param name="destination">The exact expanded output storage.</param>
    /// <param name="token">Cancels decoding between frames.</param>
    /// <exception cref="InvalidDataException">A frame is invalid or the frames do not fill the destination.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken token)
    {
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            if (source.Length < sizeof(uint))
            {
                throw new InvalidDataException("Truncated Zstandard frame identifier.");
            }

            var magic = BinaryPrimitives.ReadUInt32LittleEndian(source);
            if ((magic & SkipMask) == SkippableMagic)
            {
                source = SkipFrame(source);
                continue;
            }

            if (magic != Magic)
            {
                throw new InvalidDataException("Invalid Zstandard frame identifier.");
            }

            var result = ZstandardFrameDecoder.Decode(source, destination, token);
            source = source[result.Consumed..];
            destination = destination[result.Written..];
        }

        if (!destination.IsEmpty)
        {
            throw new InvalidDataException("The Zstandard frames did not fill the destination.");
        }
    }

    /// <summary>Skips the user data of one skippable frame.</summary>
    /// <param name="source">The remaining data, starting with a skippable frame.</param>
    /// <returns>The bytes after the skippable frame.</returns>
    /// <exception cref="InvalidDataException">The skip frame header or payload is truncated.</exception>
    private static ReadOnlySpan<byte> SkipFrame(ReadOnlySpan<byte> source)
    {
        if (source.Length < SkipHeaderLength)
        {
            throw new InvalidDataException("Truncated Zstandard skip frame header.");
        }

        var length = BinaryPrimitives.ReadUInt32LittleEndian(source[sizeof(uint)..]);
        return length <= source.Length - SkipHeaderLength
            ? source[(SkipHeaderLength + (int)length)..]
            : throw new InvalidDataException("Truncated Zstandard skip frame payload.");
    }
}
