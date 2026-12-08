// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.Asf;

namespace HyperCodecs.Tests;

/// <summary>Checks that the start of a data packet is read for its layout and that damaged headers are refused.</summary>
public sealed class AsfPacketHeaderTests
{
    /// <summary>The size a packet without its own length has.</summary>
    private const int PacketSize = 64;

    /// <summary>The packet length the stated-length packet gives.</summary>
    private const int StatedLength = 48;

    /// <summary>The padding the stated-padding packet gives.</summary>
    private const int StatedPadding = 6;

    /// <summary>The send time the packets give.</summary>
    private const uint SendTime = 0x0102_0304;

    /// <summary>The property flags the packets give.</summary>
    private const int Properties = 0x5D;

    /// <summary>The length type flags of a packet with several payloads, a double word sequence, a byte of padding length and a word of packet length.</summary>
    private const int FullFlags = 0x01 | (3 << 1) | (1 << 3) | (2 << 5);

    /// <summary>The length type flags of a packet with a word of packet length.</summary>
    private const int PacketLengthWordFlags = 2 << 5;

    /// <summary>The length type flags of a packet with a word of padding length and no packet length.</summary>
    private const int PaddingWordFlags = 2 << 3;

    /// <summary>The bytes of the header of the full-flags packet: two flag bytes, a word, a double word, a byte, a double word and a word.</summary>
    private const int FullHeaderLength = 15;

    /// <summary>The bytes of error correction data the error correction packet gives.</summary>
    private const int ErrorCorrectionBytes = 3;

    /// <summary>The error correction flags that give three bytes of error correction data.</summary>
    private const int ErrorCorrectionFlags = 0x80 | ErrorCorrectionBytes;

    /// <summary>The bytes of the header of the error correction packet: the flags, the data, two flag bytes, send time and duration.</summary>
    private const int ErrorCorrectionHeaderLength = 1 + ErrorCorrectionBytes + 8;

    /// <summary>The padding of a packet that does not fit.</summary>
    private const int TooMuchPadding = 200;

    /// <summary>The length of a packet longer than its data.</summary>
    private const int TooLong = 200;

    /// <summary>Checks the fields of a packet that states its length and padding and has a sequence number and several payloads.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_AllFieldsStated_GivesTheLayout()
    {
        var packet = new AsfTestWriter().AppendByte(FullFlags).AppendByte(Properties).AppendWord(StatedLength).AppendDoubleWord(1).AppendByte(StatedPadding).AppendDoubleWord(SendTime)
            .AppendWord(0).Zeros(PacketSize).ToArray();

        var header = AsfPacketHeader.Read(packet, PacketSize);

        await Assert.That(header.HeaderLength).IsEqualTo(FullHeaderLength);
        await Assert.That(header.PacketLength).IsEqualTo(StatedLength);
        await Assert.That(header.PayloadEnd).IsEqualTo(StatedLength - StatedPadding);
        await Assert.That(header.HasMultiplePayloads).IsTrue();
        await Assert.That(header.PropertyFlags).IsEqualTo(Properties);
        await Assert.That(header.SendTimeMilliseconds).IsEqualTo(SendTime);
    }

    /// <summary>Checks that a packet with no stated length takes the size it is given, and with no multiple payloads flag has one payload.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoStatedLength_TakesThePacketSize()
    {
        var packet = new AsfTestWriter().AppendByte(PaddingWordFlags).AppendByte(Properties).AppendWord(StatedPadding).AppendDoubleWord(SendTime).AppendWord(0).Zeros(PacketSize).ToArray();

        var header = AsfPacketHeader.Read(packet, PacketSize);

        await Assert.That(header.PacketLength).IsEqualTo(PacketSize);
        await Assert.That(header.PayloadEnd).IsEqualTo(PacketSize - StatedPadding);
        await Assert.That(header.HasMultiplePayloads).IsFalse();
    }

    /// <summary>Checks that error correction data is skipped, and the flags after it are the ones read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ErrorCorrectionData_IsSkipped()
    {
        var packet = new AsfTestWriter().AppendByte(ErrorCorrectionFlags).Zeros(ErrorCorrectionBytes).AppendByte(1).AppendByte(Properties).AppendDoubleWord(SendTime)
            .AppendWord(0).Zeros(PacketSize).ToArray();

        var header = AsfPacketHeader.Read(packet, PacketSize);

        await Assert.That(header.HeaderLength).IsEqualTo(ErrorCorrectionHeaderLength);
        await Assert.That(header.HasMultiplePayloads).IsTrue();
    }

    /// <summary>Checks that a packet that ends inside its header is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PacketEndsInsideTheHeader_Throws()
    {
        var read = static () => AsfPacketHeader.Read(new byte[1], PacketSize).PacketLength;

        await Assert.That(read).Throws<InvalidDataException>();
    }

    /// <summary>Checks that error correction data that runs past the packet is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ErrorCorrectionPastThePacket_Throws()
    {
        var read = static () => AsfPacketHeader.Read([ErrorCorrectionFlags], PacketSize).PacketLength;

        await Assert.That(read).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a packet longer than the data it was given is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PacketLongerThanItsData_Throws()
    {
        var packet = new AsfTestWriter().AppendByte(PacketLengthWordFlags).AppendByte(Properties).AppendWord(TooLong).AppendDoubleWord(SendTime).AppendWord(0).Zeros(StatedPadding).ToArray();

        await Assert.That(() => AsfPacketHeader.Read(packet, PacketSize).PacketLength).Throws<InvalidDataException>();
    }

    /// <summary>Checks that padding that does not fit between the header and the end of the packet is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PaddingLongerThanThePayloadSpace_Throws()
    {
        var packet = new AsfTestWriter().AppendByte(PaddingWordFlags).AppendByte(Properties).AppendWord(TooMuchPadding).AppendDoubleWord(SendTime).AppendWord(0).Zeros(PacketSize).ToArray();

        await Assert.That(() => AsfPacketHeader.Read(packet, PacketSize).PacketLength).Throws<InvalidDataException>();
    }
}
