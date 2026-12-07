// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using HyperCodecs.Compat;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks zlib finalization and IDAT boundaries independently from PNG decoding.</summary>
public sealed class PngDeflateTests
{
    /// <summary>Checks that even one-byte IDAT chunks retain the whole zlib trailer and the expected scanline bytes.</summary>
    /// <param name="capacity">The IDAT payload limit used to force chunk boundaries.</param>
    /// <param name="throughStream">Whether to force the stream fallback on all runtimes.</param>
    /// <param name="cancellationToken">Cancels compression and chunk validation.</param>
    /// <returns>A task that completes when the compressed stream has been checked.</returns>
    [Test]
    [Arguments(1, false)]
    [Arguments(3, false)]
    [Arguments(256, false)]
    [Arguments(1, true)]
    public async Task Encode_SplitFilterBlocksAndIdat_FinishesOneZlibStream(int capacity, bool throughStream, CancellationToken cancellationToken)
    {
        const int Width = 2;
        const uint ExpectedAdler32 = 0x33BD05C8;
        var pixels = Convert.FromHexString("F01080000F20FF8010A070017F0122FF");
        var expected = Convert.FromHexString("01F01080001F107F80042090F0017061237F");
        Span<byte> block = stackalloc byte[ImageSize.PixelBytes + 1];
        var destination = new ArrayBufferWriter<byte>();
        var rows = new PngFilteredRows(pixels, Width * ImageSize.PixelBytes);

        if (throughStream)
        {
            PngDeflate.EncodeThroughStream(rows, block, destination, capacity, cancellationToken);
        }
        else
        {
            PngDeflate.Encode(rows, block, destination, capacity, cancellationToken);
        }

        var payload = ReadPayload(destination.WrittenSpan, capacity, cancellationToken);
        var adler32 = BinaryPrimitives.ReadUInt32BigEndian(payload.AsSpan()[^sizeof(uint)..]);
        await using var source = new MemoryStream(payload, writable: false);
        await using var decoder = new ZLibStream(source, CompressionMode.Decompress);
        var actual = new byte[expected.Length];
        await decoder.ReadExactlyAsync(actual, cancellationToken);
        var excess = new byte[1];
        await Assert.That(await decoder.ReadAsync(excess, cancellationToken)).IsEqualTo(0);
        await Assert.That(adler32).IsEqualTo(ExpectedAdler32);
        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Collects IDAT payloads after verifying their bounds and CRCs.</summary>
    /// <param name="source">The encoded IDAT chunks without the outer PNG header or trailer.</param>
    /// <param name="capacity">The limit for each chunk's payload.</param>
    /// <param name="cancellationToken">Cancels chunk validation.</param>
    /// <returns>The compressed zlib bytes.</returns>
    /// <exception cref="InvalidDataException">A chunk is incorrectly framed or sized.</exception>
    private static byte[] ReadPayload(ReadOnlySpan<byte> source, int capacity, CancellationToken cancellationToken)
    {
        var position = 0;
        var payload = new ArrayBufferWriter<byte>();
        while (position < source.Length)
        {
            var chunk = PngChunk.Read(source, ref position, cancellationToken);
            if (chunk.Type != PngChunk.ImageData || chunk.Length <= 0 || chunk.Length > capacity || (position < source.Length && chunk.Length != capacity))
            {
                throw new InvalidDataException("The encoder wrote an unexpected IDAT chunk.");
            }

            payload.Write(chunk.Data(source));
        }

        return payload.WrittenSpan.ToArray();
    }
}
