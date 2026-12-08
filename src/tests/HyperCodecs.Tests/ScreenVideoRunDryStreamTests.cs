// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if !NET11_0_OR_GREATER
using HyperCodecs.Compat;

namespace HyperCodecs.Tests;

/// <summary>Checks the input stream the .NET 10 inflater path reads Screen Video blocks from.</summary>
public sealed class ScreenVideoRunDryStreamTests
{
    /// <summary>The bytes the stream holds.</summary>
    private const int Used = 4;

    /// <summary>The bytes of the buffer, more than the stream uses.</summary>
    private const int Capacity = 8;

    /// <summary>The bytes of the first read.</summary>
    private const int FirstRead = 3;

    /// <summary>Checks that the stream gives its bytes in pieces, then ends, and only notes running dry when asked for a byte after the last.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_AfterTheLastByte_NotesRunningDry()
    {
        await using var stream = new ScreenVideoRunDryStream(ScreenVideoPackets.Ramp(Capacity, 1), Used);
        var buffer = new byte[Capacity];
        await Assert.That(stream.Read(buffer, 0, FirstRead)).IsEqualTo(FirstRead);
        await Assert.That(stream.RanDry).IsFalse();
        await Assert.That(stream.Read(buffer.AsSpan())).IsEqualTo(Used - FirstRead);
        await Assert.That(buffer[0]).IsEqualTo((byte)Used);
        await Assert.That(stream.RanDry).IsFalse();
        await Assert.That(stream.Read(buffer.AsSpan())).IsEqualTo(0);
        await Assert.That(stream.RanDry).IsTrue();
    }

    /// <summary>Checks that the stream is a plain readable stream that cannot do anything else.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Stream_OtherThanReading_IsNotSupported()
    {
        await using var stream = new ScreenVideoRunDryStream([], 0);
        await Assert.That(stream.CanRead).IsTrue();
        await Assert.That(stream.CanSeek).IsFalse();
        await Assert.That(stream.CanWrite).IsFalse();
        await Assert.That(() => stream.Length).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position).Throws<NotSupportedException>();
        await Assert.That(() => stream.Position = 0).Throws<NotSupportedException>();
        await Assert.That(() => stream.Seek(0, SeekOrigin.Begin)).Throws<NotSupportedException>();
        await Assert.That(() => stream.SetLength(0)).Throws<NotSupportedException>();
        await Assert.That(stream.Flush).Throws<NotSupportedException>();
        await Assert.That(() => stream.Write([], 0, 0)).Throws<NotSupportedException>();
    }
}
#endif
