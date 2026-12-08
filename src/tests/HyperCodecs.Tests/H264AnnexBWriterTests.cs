// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks that the Annex B writer keeps a zero run that imitates a start code out of the payload.</summary>
public sealed class H264AnnexBWriterTests
{
    /// <summary>The NAL unit type of the unit the tests write.</summary>
    private const int UnitType = 5;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The value after two zero bytes that needs an emulation prevention byte.</summary>
    private const uint NeedsEscape = 0x02;

    /// <summary>The emulation prevention byte.</summary>
    private const byte Escape = 0x03;

    /// <summary>The value after two zero bytes that needs none.</summary>
    private const uint NeedsNone = 0x04;

    /// <summary>The length of a start code and the NAL unit header.</summary>
    private const int HeaderLength = 5;

    /// <summary>Checks that a byte that could finish a start code after two zero bytes is escaped when it is written as bits.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteBits_ByteAfterTwoZeros_GetsAnEscapeByte()
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new H264AnnexBWriter(output);
        writer.StartNetworkAbstractionLayer(UnitType);
        writer.WriteBits(0, ByteBits);
        writer.WriteBits(0, ByteBits);
        writer.WriteBits(NeedsEscape, ByteBits);

        await Assert.That(output.WrittenSpan[HeaderLength..].ToArray()).IsEquivalentTo(new byte[] { 0, 0, Escape, (byte)NeedsEscape });
    }

    /// <summary>Checks that a byte that cannot finish a start code is left as it is.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteBits_ByteAfterTwoZeros_IsLeftWhenItCannotImitateAStartCode()
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new H264AnnexBWriter(output);
        writer.StartNetworkAbstractionLayer(UnitType);
        writer.WriteBits(0, ByteBits);
        writer.WriteBits(0, ByteBits);
        writer.WriteBits(NeedsNone, ByteBits);

        await Assert.That(output.WrittenSpan[HeaderLength..].ToArray()).IsEquivalentTo(new byte[] { 0, 0, (byte)NeedsNone });
    }

    /// <summary>Checks that bytes written whole are escaped when a zero run from the bits before them meets them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteBytes_AfterZeroBytes_AreEscaped()
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new H264AnnexBWriter(output);
        writer.StartNetworkAbstractionLayer(UnitType);
        writer.WriteBits(0, ByteBits);
        writer.WriteBits(0, ByteBits);
        writer.WriteBytes([(byte)NeedsEscape, (byte)NeedsNone]);

        await Assert.That(output.WrittenSpan[HeaderLength..].ToArray()).IsEquivalentTo(new byte[] { 0, 0, Escape, (byte)NeedsEscape, (byte)NeedsNone });
    }

    /// <summary>Checks that a zero byte at the end of bytes written whole is remembered, so the next byte that needs escaping is escaped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task WriteBytes_EndingInAZero_EscapesTheNextBytes()
    {
        var output = new ArrayBufferWriter<byte>();
        var writer = new H264AnnexBWriter(output);
        writer.StartNetworkAbstractionLayer(UnitType);
        writer.WriteBytes([(byte)NeedsNone, 0]);
        writer.WriteBits(0, ByteBits);
        writer.WriteBits(NeedsEscape, ByteBits);

        await Assert.That(output.WrittenSpan[HeaderLength..].ToArray()).IsEquivalentTo(new byte[] { (byte)NeedsNone, 0, 0, Escape, (byte)NeedsEscape });
    }
}
