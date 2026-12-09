// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks that the write-only IDAT stream rejects reading and seeking.</summary>
public sealed class PngIdatOutputTests
{
    /// <summary>The chunk capacity used by the fixture.</summary>
    private const int Capacity = 16;

    /// <summary>Reports a write-only, non-seekable stream.</summary>
    /// <param name="token">Cancels the stream.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Capabilities_AreWriteOnly(CancellationToken token)
    {
        await using var stream = new PngIdatOutput<ArrayBufferWriter<byte>>(new(), Capacity, token);
        await Assert.That(stream.CanRead).IsFalse();
        await Assert.That(stream.CanSeek).IsFalse();
        await Assert.That(stream.CanWrite).IsTrue();
    }

    /// <summary>Throws from every member that needs a readable or seekable stream.</summary>
    /// <param name="token">Cancels the stream.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Members_ThatNeedSeeking_Throw(CancellationToken token)
    {
        await using var stream = new PngIdatOutput<ArrayBufferWriter<byte>>(new(), Capacity, token);
        await Assert.That(() => stream.Length).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position = 0).Throws<NotSupportedException>();
        await Assert.That(() => stream.Read(new byte[1], 0, 1)).Throws<NotSupportedException>();
        await Assert.That(() => stream.Seek(0, SeekOrigin.Begin)).Throws<NotSupportedException>();
        await Assert.That(() => stream.SetLength(0)).Throws<NotSupportedException>();
    }
}
