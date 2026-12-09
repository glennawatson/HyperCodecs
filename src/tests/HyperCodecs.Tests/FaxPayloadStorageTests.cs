// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the pooled fax payload storage and the interface writer that owns it.</summary>
public sealed class FaxPayloadStorageTests
{
    /// <summary>Checks that releasing storage that never grew has nothing to return.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Release_NeverGrown_LeavesNoWrittenBytes()
    {
        var storage = new FaxPayloadStorage(1);
        storage.Release();
        storage.Release();
        await Assert.That(storage.WrittenSpan.Length).IsEqualTo(0);
    }

    /// <summary>Checks that a request that no array can hold is refused without allocating.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetSpan_RequestLargerThanAnyArray_Throws()
    {
        var storage = new FaxPayloadStorage(1);
        try
        {
            await Assert.That(() => storage.GetSpan(int.MaxValue)).Throws<InvalidOperationException>();
        }
        finally
        {
            storage.Release();
        }
    }

    /// <summary>Checks that the interface writer commits, exposes and resets bytes through its storage.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Advance_ThroughBufferWriter_KeepsWrittenBytesUntilReset()
    {
        const int Length = 2;
        using var buffer = new FaxPayloadBuffer();
        IBufferWriter<byte> writer = buffer;
        "ab"u8.CopyTo(writer.GetSpan(Length));
        writer.Advance(Length);
        "cd"u8.CopyTo(writer.GetMemory(Length).Span);
        writer.Advance(Length);
        await Assert.That(buffer.WrittenSpan.SequenceEqual("abcd"u8)).IsTrue();
        buffer.Reset();
        await Assert.That(buffer.WrittenSpan.Length).IsEqualTo(0);
    }
}
