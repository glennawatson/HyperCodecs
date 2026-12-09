// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Tests how a Rice payload is staged and flushed to the slice.</summary>
public sealed class Ffv1RiceBitWriterTests
{
    /// <summary>The bytes of the staging buffer.</summary>
    private const int Capacity = 8;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits that fill the staging buffer.</summary>
    private const int FullBits = Capacity * ByteBits;

    /// <summary>The bits written at a time.</summary>
    private const int Chunk = 16;

    /// <summary>Checks that a payload that exactly fills the staging buffer is flushed whole.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Finish_AfterTheStagingBufferFilled_FlushesEveryByte()
    {
        var destination = new ArrayBufferWriter<byte>();
        Fill(destination, FullBits);
        await Assert.That(destination.WrittenCount).IsEqualTo(Capacity);
    }

    /// <summary>Checks that a payload longer than the staging buffer is flushed in pieces and none is lost.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Write_MoreThanTheStagingBuffer_FlushesEveryByte()
    {
        var destination = new ArrayBufferWriter<byte>();
        Fill(destination, FullBits + Chunk);
        await Assert.That(destination.WrittenCount).IsEqualTo(Capacity + (Chunk / ByteBits));
    }

    /// <summary>Writes a number of one bits and finishes.</summary>
    /// <param name="destination">Receives the bytes.</param>
    /// <param name="bits">The bits to write, a multiple of sixteen.</param>
    private static void Fill(ArrayBufferWriter<byte> destination, int bits)
    {
        Span<byte> buffer = stackalloc byte[Capacity];
        var writer = new Ffv1RiceBitWriter(destination, buffer, 0, 0);
        for (var written = 0; written < bits; written += Chunk)
        {
            writer.Write(ushort.MaxValue, Chunk);
        }

        writer.Finish();
    }
}
