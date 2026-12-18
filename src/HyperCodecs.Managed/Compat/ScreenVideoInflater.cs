// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if NET11_0_OR_GREATER
using System.Buffers;
#endif
using System.IO.Compression;

namespace HyperCodecs.Compat;

/// <summary>
/// Expands the zlib data of a Screen Video block into a caller's buffer. A block can be primed: the deflate window is first filled with
/// the bytes of an earlier block, the way Flash Screen Video version 2 compresses a block against its predecessor.
/// </summary>
/// <remarks>The Adler-32 trailer is not checked: a primed block's trailer covers the priming bytes too, and the deflate data already ends at its final block.</remarks>
internal sealed class ScreenVideoInflater : IDisposable
{
    /// <summary>The bytes of a zlib header.</summary>
    private const int HeaderBytes = 2;

    /// <summary>The bytes of the header of a stored deflate block: its flag byte, its length and the complement of its length.</summary>
    private const int StoredHeaderBytes = 5;

    /// <summary>The most priming bytes put in one stored block, which is also the size of the buffer that takes the expanded priming bytes.</summary>
    private const int PrimeChunkBytes = 4096;

    /// <summary>The low four bits of the first zlib byte, which name deflate.</summary>
    private const int MethodMask = 0x0F;

    /// <summary>The method number of deflate.</summary>
    private const int DeflateMethod = 8;

    /// <summary>The number a zlib header's two bytes read as one number must divide by.</summary>
    private const int HeaderCheckDivisor = 31;

    /// <summary>The flag in the second zlib byte that says a preset dictionary follows, which a block never has.</summary>
    private const int DictionaryFlag = 0x20;

    /// <summary>The bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The mask of the low byte of a length.</summary>
    private const int ByteMask = 0xFF;

    /// <summary>Takes the priming bytes the inflater writes and the bytes that come after the last expected one.</summary>
    private readonly byte[] _discard = new byte[PrimeChunkBytes];

#if NET11_0_OR_GREATER
    /// <summary>The raw deflate inflater, reused for every block.</summary>
    private readonly DeflateDecoder _decoder = new();
#else
    /// <summary>The input of the block being expanded: stored blocks for the priming bytes, then the block's deflate data.</summary>
    private byte[] _input = [];
#endif

    /// <inheritdoc/>
#if NET11_0_OR_GREATER
    public void Dispose() => _decoder.Dispose();
#else
    public void Dispose() => _input = [];
#endif

    /// <summary>Expands a block.</summary>
    /// <param name="primer">The bytes that fill the deflate window first, or empty for a block that carries its own zlib header.</param>
    /// <param name="compressed">The block's data: with a zlib header when there are no priming bytes, without one when there are.</param>
    /// <param name="output">Receives the expanded bytes. The data must not expand past it.</param>
    /// <param name="cancellationToken">Stops the expansion.</param>
    /// <returns>The bytes written to <paramref name="output"/>.</returns>
    /// <exception cref="InvalidDataException">The data is not a complete deflate stream, or expands past <paramref name="output"/>.</exception>
    internal int Inflate(ReadOnlySpan<byte> primer, ReadOnlySpan<byte> compressed, Span<byte> output, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!primer.IsEmpty)
        {
            return InflateRaw(primer, compressed, output);
        }

        CheckHeader(compressed);
        return InflateRaw(primer, compressed[HeaderBytes..], output);
    }

    /// <summary>Checks that the data starts with the header of a zlib stream that has no preset dictionary.</summary>
    /// <param name="compressed">The block's data.</param>
    /// <exception cref="InvalidDataException">The header is missing or is not one this decoder reads.</exception>
    private static void CheckHeader(ReadOnlySpan<byte> compressed)
    {
        if (compressed.Length < HeaderBytes
            || (compressed[0] & MethodMask) != DeflateMethod
            || ((compressed[0] << ByteBits) | compressed[1]) % HeaderCheckDivisor != 0
            || (compressed[1] & DictionaryFlag) != 0)
        {
            throw new InvalidDataException("A Screen Video block does not start with a zlib header.");
        }
    }

    /// <summary>Writes the header of a stored, not final, deflate block.</summary>
    /// <param name="header">Receives the header.</param>
    /// <param name="length">The bytes the block holds.</param>
    private static void WriteStoredHeader(Span<byte> header, int length)
    {
        var complement = ~length;
        header[0] = 0;
        header[1] = (byte)(length & ByteMask);
        header[2] = (byte)(length >> ByteBits);
        header[3] = (byte)(complement & ByteMask);
        header[4] = (byte)((complement >> ByteBits) & ByteMask);
    }

#if NET11_0_OR_GREATER
    /// <summary>Expands raw deflate data after the window is primed.</summary>
    /// <param name="primer">The bytes that fill the window, or empty.</param>
    /// <param name="deflate">The deflate data.</param>
    /// <param name="output">Receives the expanded bytes.</param>
    /// <returns>The bytes written.</returns>
    /// <exception cref="InvalidDataException">The data is invalid, incomplete or too long.</exception>
    private int InflateRaw(ReadOnlySpan<byte> primer, ReadOnlySpan<byte> deflate, Span<byte> output)
    {
        _decoder.Reset();
        Prime(primer);
        var status = _decoder.Decompress(deflate, output, out _, out var written);
        return status switch
        {
            OperationStatus.Done => written,
            OperationStatus.NeedMoreData => throw new InvalidDataException("A Screen Video block ends before its deflate data does."),
            OperationStatus.DestinationTooSmall => throw new InvalidDataException("A Screen Video block expands past its size."),
            _ => throw new InvalidDataException("A Screen Video block holds invalid deflate data."),
        };
    }

    /// <summary>Feeds the priming bytes to the inflater as stored blocks, so they fill its window and nothing is expected to follow them yet.</summary>
    /// <param name="primer">The bytes that fill the window.</param>
    private void Prime(ReadOnlySpan<byte> primer)
    {
        Span<byte> header = stackalloc byte[StoredHeaderBytes];
        while (!primer.IsEmpty)
        {
            var chunk = primer[..Math.Min(primer.Length, PrimeChunkBytes)];
            WriteStoredHeader(header, chunk.Length);

            // Both calls consume everything they are given and ask for more, so their results carry nothing.
            _ = _decoder.Decompress(header, _discard, out _, out _);
            _ = _decoder.Decompress(chunk, _discard, out _, out _);
            primer = primer[chunk.Length..];
        }
    }
#else
    /// <summary>Expands raw deflate data after the window is primed.</summary>
    /// <param name="primer">The bytes that fill the window, or empty.</param>
    /// <param name="deflate">The deflate data.</param>
    /// <param name="output">Receives the expanded bytes.</param>
    /// <returns>The bytes written.</returns>
    /// <exception cref="InvalidDataException">The data is invalid, incomplete or too long.</exception>
    private int InflateRaw(ReadOnlySpan<byte> primer, ReadOnlySpan<byte> deflate, Span<byte> output)
    {
        var length = BuildInput(primer, deflate);
        var input = new ScreenVideoRunDryStream(_input, length);
        using var stream = new DeflateStream(input, CompressionMode.Decompress);
        SkipPrimer(stream, primer.Length);
        var written = stream.ReadAtLeast(output, output.Length, false);
        if (stream.Read(_discard, 0, 1) != 0)
        {
            throw new InvalidDataException("A Screen Video block expands past its size.");
        }

        // The inflater asks for more input only when the data stops before its last block, and this runtime's stream does not report that itself.
        return input.RanDry ? throw new InvalidDataException("A Screen Video block ends before its deflate data does.") : written;
    }

    /// <summary>Joins the priming bytes, as stored blocks, and the deflate data in one buffer.</summary>
    /// <param name="primer">The bytes that fill the window, or empty.</param>
    /// <param name="deflate">The deflate data.</param>
    /// <returns>The bytes of the buffer in use.</returns>
    private int BuildInput(ReadOnlySpan<byte> primer, ReadOnlySpan<byte> deflate)
    {
        var chunks = (primer.Length + PrimeChunkBytes - 1) / PrimeChunkBytes;
        var length = primer.Length + (chunks * StoredHeaderBytes) + deflate.Length;
        if (_input.Length < length)
        {
            _input = new byte[length];
        }

        var position = 0;
        while (!primer.IsEmpty)
        {
            var chunk = primer[..Math.Min(primer.Length, PrimeChunkBytes)];
            WriteStoredHeader(_input.AsSpan(position, StoredHeaderBytes), chunk.Length);
            chunk.CopyTo(_input.AsSpan(position + StoredHeaderBytes));
            position += StoredHeaderBytes + chunk.Length;
            primer = primer[chunk.Length..];
        }

        deflate.CopyTo(_input.AsSpan(position));
        return length;
    }

    /// <summary>Reads and drops the expanded priming bytes.</summary>
    /// <param name="stream">The inflater.</param>
    /// <param name="count">The bytes to drop.</param>
    private void SkipPrimer(DeflateStream stream, int count)
    {
        while (count > 0)
        {
            var chunk = Math.Min(count, PrimeChunkBytes);
            stream.ReadExactly(_discard.AsSpan(0, chunk));
            count -= chunk;
        }
    }
#endif
}
