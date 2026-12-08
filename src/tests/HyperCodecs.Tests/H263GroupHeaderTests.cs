// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests the group headers and the extended motion codes of H.263.</summary>
public sealed class H263GroupHeaderTests
{
    /// <summary>The bits of the group start code.</summary>
    private const int StartBits = 17;

    /// <summary>The bits of the group number.</summary>
    private const int NumberBits = 5;

    /// <summary>The bits of the frame identifier.</summary>
    private const int IdentifierBits = 2;

    /// <summary>The group number the tests use.</summary>
    private const uint Group = 3;

    /// <summary>The quantizer the tests use.</summary>
    private const uint Quantizer = 9;

    /// <summary>The bytes of the buffers.</summary>
    private const int BufferBytes = 16;

    /// <summary>The number of bytes that are all ones.</summary>
    private const int OnesBytes = 16;

    /// <summary>Bytes with no group header in them.</summary>
    private static readonly byte[] AllOnes = [0xFF, 0xFF, 0xFF, 0xFF];

    /// <summary>Checks that a group header is read, and that the quantizer comes from it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_GroupHeader_ReadsTheQuantizer()
    {
        var reader = new MostSignificantBitReader(Header(Group));
        var quantizer = 1;
        await Assert.That(H263GroupHeader.TryRead(ref reader, (int)Group, ref quantizer)).IsTrue();
        await Assert.That(quantizer).IsEqualTo((int)Quantizer);
    }

    /// <summary>Checks that a group header that names another group is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_OtherGroupNumber_ThrowsInvalidData() => await Assert.That(static () => ReadOther()).Throws<InvalidDataException>();

    /// <summary>Checks that nothing is read when there is no group header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryRead_NoGroupHeader_ReturnsFalse()
    {
        var reader = new MostSignificantBitReader(AllOnes);
        var quantizer = 1;
        var read = H263GroupHeader.TryRead(ref reader, (int)Group, ref quantizer);
        var position = reader.BitPosition;
        await Assert.That(read).IsFalse();
        await Assert.That(position).IsEqualTo(0L);
    }

    /// <summary>Checks that an extended motion difference that is too large is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_EndlessMagnitude_ThrowsInvalidData() => await Assert.That(static () => ReadMagnitude()).Throws<InvalidDataException>();

    /// <summary>Reads a group header that names the wrong group.</summary>
    private static void ReadOther()
    {
        var reader = new MostSignificantBitReader(Header(Group + 1));
        var quantizer = 1;
        _ = H263GroupHeader.TryRead(ref reader, (int)Group, ref quantizer);
    }

    /// <summary>Reads a motion difference made of continuation bits only.</summary>
    private static void ReadMagnitude()
    {
        var data = new byte[OnesBytes];
        data.AsSpan().Fill(byte.MaxValue);
        data[0] = 0x7F;
        var reader = new MostSignificantBitReader(data);
        _ = H263ExtendedMotionCodes.Read(ref reader, default);
    }

    /// <summary>Writes a group header.</summary>
    /// <param name="group">The group number.</param>
    /// <returns>The bytes.</returns>
    private static byte[] Header(uint group)
    {
        Span<byte> storage = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(storage);
        writer.Write(1, StartBits);
        writer.Write(group, NumberBits);
        writer.Write(0, IdentifierBits);
        writer.Write(Quantizer, H263GroupHeader.QuantizerBits);
        return storage[..writer.Complete()].ToArray();
    }
}
