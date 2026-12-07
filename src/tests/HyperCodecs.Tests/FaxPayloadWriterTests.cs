// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that a readonly writer view updates the caller's pooled fax payload.</summary>
public sealed class FaxPayloadWriterTests
{
    /// <summary>Checks that writes through copied views update the same payload length and contents.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Advance_ThroughCopiedWriterViews_UpdatesOriginalStorage()
    {
        var storage = new FaxPayloadStorage(1);
        try
        {
            var writer = new FaxPayloadWriter(ref storage);
            Append(writer, "first"u8, useMemory: false);
            Append(writer, "second"u8, useMemory: true);
            await Assert.That(storage.WrittenSpan.SequenceEqual("firstsecond"u8)).IsTrue();
        }
        finally
        {
            storage.Release();
        }
    }

    /// <summary>Writes bytes through the same constrained interface used by the encoders.</summary>
    /// <typeparam name="TWriter">The writable payload view.</typeparam>
    /// <param name="writer">A copy of the writer view.</param>
    /// <param name="bytes">The bytes to append.</param>
    /// <param name="useMemory">Whether to reserve memory instead of a span.</param>
    private static void Append<TWriter>(TWriter writer, ReadOnlySpan<byte> bytes, bool useMemory)
        where TWriter : IBufferWriter<byte>, allows ref struct
    {
        bytes.CopyTo(useMemory ? writer.GetMemory(bytes.Length).Span : writer.GetSpan(bytes.Length));
        writer.Advance(bytes.Length);
    }
}
