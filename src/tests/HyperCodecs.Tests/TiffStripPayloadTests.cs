// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks the pooled output adapter used by TIFF compression sessions.</summary>
public sealed class TiffStripPayloadTests
{
    /// <summary>Commits memory through the writer interface and rejects further rentals after disposal.</summary>
    /// <param name="cancellationToken">Cancels forwarding the committed bytes.</param>
    /// <returns>The ownership and byte assertions.</returns>
    [Test]
    public async Task PooledWriter_GetMemoryAndDispose_PreservesOnlyCommittedBytes(CancellationToken cancellationToken)
    {
        using var payload = new TiffStripPayload();
        IBufferWriter<byte> writer = payload;
        CommitOne(writer);
        var output = new ArrayBufferWriter<byte>();
        payload.CopyTo(output, cancellationToken);
        await Assert.That(Convert.ToHexString(output.WrittenSpan)).IsEqualTo("01");
        ((IDisposable)payload).Dispose();
        await Assert.That(() => writer.GetMemory(1)).Throws<ObjectDisposedException>();
    }

    /// <summary>Checks that the borrowed writer commits memory to its caller-owned buffer.</summary>
    /// <param name="cancellationToken">Cancels writing the committed bytes.</param>
    /// <returns>The exact byte assertion.</returns>
    [Test]
    public async Task BorrowedWriter_GetMemory_CommitsToOwner(CancellationToken cancellationToken)
    {
        var payload = default(TiffStripBuffer);
        try
        {
            CommitOne(new TiffStripBufferWriter(ref payload));
            await using var output = new MemoryStream();
            await payload.WriteToStreamAsync(output, cancellationToken);
            await Assert.That(Convert.ToHexString(output.GetBuffer().AsSpan(0, (int)output.Length))).IsEqualTo("01");
        }
        finally
        {
            payload.Dispose();
        }
    }

    /// <summary>Writes one committed byte through the buffer writer contract.</summary>
    /// <typeparam name="TWriter">The pooled writer implementation.</typeparam>
    /// <param name="writer">The current output.</param>
    private static void CommitOne<TWriter>(TWriter writer)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        writer.GetMemory(1).Span[0] = 1;
        writer.Advance(1);
    }
}
