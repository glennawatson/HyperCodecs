// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Bits;
using HyperCodecs.Checksums;
using HyperCodecs.Compression.Deflate;

namespace HyperCodecs.Compression;

/// <summary>Reads a complete RFC 1950 zlib member directly into the caller's output span.</summary>
internal static class Zlib
{
    /// <summary>The CMF and FLG prefix length.</summary>
    private const int HeaderBytes = 2;

    /// <summary>Decodes the first zlib member and validates its Adler-32 trailer.</summary>
    /// <param name="source">The bounded compressed segment.</param>
    /// <param name="destination">The exact expanded segment length.</param>
    /// <param name="token">Cancels decompression and checksum validation.</param>
    /// <exception cref="InvalidDataException">The member is malformed or its checksum or output length does not match.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var window = ReadWindow(source);
        var reader = new LeastSignificantBitReader(source[HeaderBytes..]);
        DeflateBlocks.Decode(ref reader, destination, window, token);
        var expected = BinaryPrimitives.ReadUInt32BigEndian(reader.ReadAligned(sizeof(uint)));
        if (expected != Adler32.Compute(destination, token))
        {
            throw new InvalidDataException("The zlib Adler-32 checksum does not match the expanded bytes.");
        }
    }

    /// <summary>Reads CINFO and checks CM, FCHECK and FDICT (RFC 1950 §2.2).</summary>
    /// <param name="source">The bounded zlib segment.</param>
    /// <returns>The maximum match distance advertised by the header.</returns>
    /// <exception cref="InvalidDataException">The zlib header is unsupported or invalid.</exception>
    private static int ReadWindow(ReadOnlySpan<byte> source)
    {
        const int DeflateMethod = 8;
        const int MethodBits = 4;
        const int MethodMask = (1 << MethodBits) - 1;
        const int MaximumWindowCode = 7;
        const int SmallestWindowBits = 8;
        const int HeaderDivisor = 31;
        const int DictionaryMask = 0x20;
        if (source.Length < HeaderBytes + sizeof(uint))
        {
            throw new InvalidDataException("Truncated zlib member.");
        }

        var method = source[0];
        var window = method >> MethodBits;
        if ((method & MethodMask) != DeflateMethod || window > MaximumWindowCode || (source[1] & DictionaryMask) != 0
            || BinaryPrimitives.ReadUInt16BigEndian(source) % HeaderDivisor != 0)
        {
            throw new InvalidDataException("Invalid zlib header or unsupported preset dictionary.");
        }

        return 1 << (window + SmallestWindowBits);
    }
}
