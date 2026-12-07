// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks bounded, cancellable copying to an image writer.</summary>
public sealed class ImageBufferWritesTests
{
    /// <summary>Appends complete and partial chunks without changing earlier output.</summary>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>A task that checks the complete byte sequence.</returns>
    [Test]
    public async Task Write_AppendsTheUnpaddedPayload(CancellationToken cancellationToken)
    {
        const int ChunkBytes = 2;
        var writer = new ArrayBufferWriter<byte>();
        writer.Write("HEAD"u8);
        ImageBufferWrites.Write("abcde"u8, writer, ChunkBytes, cancellationToken);
        await Assert.That(writer.WrittenSpan.SequenceEqual("HEADabcde"u8)).IsTrue();
    }

    /// <summary>Leaves the destination empty when cancellation is requested before writing.</summary>
    /// <returns>A task that verifies cancellation and the writer count.</returns>
    [Test]
    public async Task Write_WhenCanceledDoesNotAppendBytes()
    {
        var writer = new ArrayBufferWriter<byte>();
        var canceled = new CancellationToken(canceled: true);
        await Assert.That(() => ImageBufferWrites.Write("abc"u8, writer, 1, canceled)).Throws<OperationCanceledException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }
}
