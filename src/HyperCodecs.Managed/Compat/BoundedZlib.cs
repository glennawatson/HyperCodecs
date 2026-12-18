// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if NET11_0_OR_GREATER
using System.Buffers;
#endif
using System.IO.Compression;
#if !NET11_0_OR_GREATER
using HyperCodecs.Compression;
#endif

namespace HyperCodecs.Compat;

/// <summary>Inflates a contiguous zlib segment into a caller-sized buffer.</summary>
internal static class BoundedZlib
{
#if !NET11_0_OR_GREATER
    /// <summary>The largest tested short strip that favours the direct decoder in both stored and repeated data.</summary>
    private const int ShortSegmentBytes = 4_096;

    /// <summary>The position of the first block header after CMF and FLG.</summary>
    private const int FirstBlock = 2;

    /// <summary>The BTYPE bits, excluding BFINAL.</summary>
    private const int BlockTypeMask = 0b110;

    /// <summary>The greatest BTYPE byte pattern that does not require a dynamic table.</summary>
    private const int FixedBlockType = 0b010;
#endif

    /// <summary>Inflates a complete zlib member and verifies the requested expanded length.</summary>
    /// <param name="source">The zlib stream.</param>
    /// <param name="destination">The exact uncompressed segment size.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <exception cref="InvalidDataException">The stream is malformed or has the wrong decoded length.</exception>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
#if NET11_0_OR_GREATER
        using var inflater = new ZLibDecoder();
        DecodeMember(inflater, source, destination);
#else
        // Short stored and fixed tiles beat the stream setup cost. Large or dynamic members favour the framework inflater.
        if (destination.Length <= ShortSegmentBytes && source.Length > FirstBlock && (source[FirstBlock] & BlockTypeMask) <= FixedBlockType)
        {
            Zlib.Decode(source, destination, cancellationToken);
        }
        else
        {
            DecodeBorrowedStream(source, destination, cancellationToken);
        }
#endif
        cancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>Uses the framework inflater for callers where it has lower measured decode time.</summary>
    /// <param name="source">The zlib stream.</param>
    /// <param name="destination">The exact uncompressed segment size.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <exception cref="InvalidDataException">The stream is malformed or has the wrong decoded length.</exception>
    internal static void DecodeFramework(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
#if NET11_0_OR_GREATER
        Decode(source.Span, destination, cancellationToken);
#else
        cancellationToken.ThrowIfCancellationRequested();
        using var input = new StrictZlibInput(source);
        DecodeStream(input, destination, cancellationToken);
#endif
    }

#if NET11_0_OR_GREATER
    /// <summary>Inflates one member with the caller's decoder, checking its output boundary.</summary>
    /// <param name="inflater">The decoder at the start of a member.</param>
    /// <param name="source">The compressed bytes.</param>
    /// <param name="destination">The exact expanded length.</param>
    /// <exception cref="InvalidDataException">The member is malformed or expands to the wrong length.</exception>
    internal static void DecodeMember(ZLibDecoder inflater, ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var status = inflater.Decompress(source, destination, out var consumed, out var written);
        if (status == OperationStatus.DestinationTooSmall && written == destination.Length)
        {
            // Leave room for the decoder to finish the member without accepting extra output.
            Span<byte> extra = stackalloc byte[1];
            status = inflater.Decompress(source[consumed..], extra, out _, out var excess);
            if (excess != 0)
            {
                throw new InvalidDataException("The zlib member expands past the segment boundary.");
            }
        }

        if (status != OperationStatus.Done || written != destination.Length)
        {
            throw new InvalidDataException("Invalid zlib member or uncompressed segment length.");
        }
    }
#else
    /// <summary>Inflates a borrowed segment while its bytes are pinned.</summary>
    /// <param name="source">The complete zlib member.</param>
    /// <param name="destination">The exact expanded length.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    private static unsafe void DecodeBorrowedStream(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        fixed (byte* address = source)
        {
            using var input = new StrictZlibInput((nint)address, source.Length);
            DecodeStream(input, destination, cancellationToken);
        }
    }

    /// <summary>Reads the exact output length and requires the zlib stream to finish.</summary>
    /// <param name="input">The stream over the complete zlib member.</param>
    /// <param name="destination">The exact expanded length.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <exception cref="InvalidDataException">The member expands to an unexpected length.</exception>
    private static void DecodeStream(StrictZlibInput input, Span<byte> destination, CancellationToken cancellationToken)
    {
        try
        {
            using var decoder = new ZLibStream(input, CompressionMode.Decompress, leaveOpen: true);
            ReadMember(decoder, destination, cancellationToken);
        }
        catch (IOException error)
        {
            // The input is memory-backed; I/O errors here originate in the inflater.
            throw new InvalidDataException("Invalid zlib member.", error);
        }
    }

    /// <summary>Reads exactly one complete member without accepting extra output bytes.</summary>
    /// <param name="decoder">The stream inflater.</param>
    /// <param name="destination">The exact expanded length.</param>
    /// <param name="cancellationToken">Cancels decompression.</param>
    /// <exception cref="InvalidDataException">The member expands to an unexpected length.</exception>
    private static void ReadMember(ZLibStream decoder, Span<byte> destination, CancellationToken cancellationToken)
    {
        while (!destination.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = decoder.Read(destination);
            if (count == 0)
            {
                throw new InvalidDataException("Truncated zlib member.");
            }

            destination = destination[count..];
        }

        Span<byte> extra = stackalloc byte[1];
        if (decoder.Read(extra) != 0)
        {
            throw new InvalidDataException("The zlib member expands past the segment boundary.");
        }
    }
#endif
}
