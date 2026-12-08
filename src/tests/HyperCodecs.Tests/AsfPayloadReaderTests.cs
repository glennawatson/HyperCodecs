// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.AsfTestFiles;
using static HyperCodecs.Tests.AsfTestReads;

namespace HyperCodecs.Tests;

/// <summary>Checks that the payloads of ASF data packets turn into the right media objects: single, multiple, compressed and damaged.</summary>
public sealed class AsfPayloadReaderTests
{
    /// <summary>The track of the sound stream.</summary>
    private const int AudioTrack = 0;

    /// <summary>The track of the picture stream.</summary>
    private const int VideoTrack = 1;

    /// <summary>The bytes of a sound object.</summary>
    private const int AudioLength = 40;

    /// <summary>The bytes of a picture object.</summary>
    private const int VideoLength = 30;

    /// <summary>The presentation time of the second sound object in milliseconds.</summary>
    private const int LaterMilliseconds = 100;

    /// <summary>The seconds of the second sound object's presentation time.</summary>
    private const double LaterSeconds = 0.1;

    /// <summary>The seconds a sound object of <see cref="AudioLength"/> bytes lasts at the stream's rate.</summary>
    private const double AudioSeconds = (double)AudioLength / BytesPerSecond;

    /// <summary>The milliseconds between the objects of a compressed payload.</summary>
    private const int Delta = 20;

    /// <summary>The first presentation time of a compressed payload in milliseconds.</summary>
    private const uint CompressedStart = 200;

    /// <summary>The send time of the packets that carry it, in milliseconds.</summary>
    private const int SendMilliseconds = 250;

    /// <summary>The seconds of <see cref="SendMilliseconds"/>.</summary>
    private const double SendSeconds = 0.25;

    /// <summary>The bytes of the pieces of a compressed payload.</summary>
    private const int PieceLength = 5;

    /// <summary>A stream number no stream has.</summary>
    private const int UnknownStream = 9;

    /// <summary>A length that overruns every packet.</summary>
    private const int Overrun = 1000;

    /// <summary>The bytes of replicated data that no payload kind uses.</summary>
    private const int OddReplicatedLength = 5;

    /// <summary>The seed of the second block of bytes a test makes.</summary>
    private const int SecondSeed = 50;

    /// <summary>The seed of the third block of bytes a test makes.</summary>
    private const int ThirdSeed = 100;

    /// <summary>The seconds of the third object of a compressed payload.</summary>
    private const double ThirdCompressedSeconds = 0.24;

    /// <summary>The seconds of the first object of a compressed payload.</summary>
    private const double FirstCompressedSeconds = 0.2;

    /// <summary>The objects a compressed payload of three pieces and an empty one holds.</summary>
    private const int CompressedObjects = 3;

    /// <summary>The last piece's place in a compressed payload with an empty piece before it.</summary>
    private const int LastPiece = 2;

    /// <summary>Checks that a packet of several payloads gives one object for each, with the key flag, timing and the sound's duration from its byte rate.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_MultiplePayloads_ReturnsEachObject()
    {
        var audioA = Bytes(AudioLength, 1);
        var picture = Bytes(VideoLength, SecondSeed);
        var audioB = Bytes(AudioLength, ThirdSeed);
        var layout = AsfTestPacketLayout.MultiplePayloads(PacketSize);

        var reads = ReadAll(Standard(Packet(layout, Whole(AudioNumber, false, 0, 0, audioA), Whole(VideoNumber, true, 0, 0, picture), Whole(AudioNumber, false, 1, LaterMilliseconds, audioB))));

        await Assert.That(reads.Count).IsEqualTo(CompressedObjects);
        await Assert.That(reads[0].Track).IsEqualTo(AudioTrack);
        await Assert.That(reads[0].Time).IsEqualTo(0);
        await Assert.That(reads[0].Duration).IsEqualTo(AudioSeconds);
        await Assert.That(reads[0].IsKey).IsTrue();
        await Assert.That(reads[0].Data).IsEquivalentTo(audioA);
        await Assert.That(reads[1].Track).IsEqualTo(VideoTrack);
        await Assert.That(reads[1].Duration).IsEqualTo(0);
        await Assert.That(reads[1].IsKey).IsTrue();
        await Assert.That(reads[1].Data).IsEquivalentTo(picture);
        await Assert.That(reads[LastPiece].Time).IsEqualTo(LaterSeconds);
        await Assert.That(reads[LastPiece].Data).IsEquivalentTo(audioB);
    }

    /// <summary>Checks that a picture payload without the key bit is not a key frame, and that sound is a key whatever the bit says.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PictureWithoutKeyBit_IsNotAKeyFrame()
    {
        var layout = AsfTestPacketLayout.MultiplePayloads(PacketSize);

        var reads = ReadAll(Standard(Packet(layout, Whole(VideoNumber, false, 0, 0, Bytes(VideoLength, 0)), Whole(AudioNumber, false, 0, 0, Bytes(AudioLength, 0)))));

        await Assert.That(reads[0].IsKey).IsFalse();
        await Assert.That(reads[1].IsKey).IsTrue();
    }

    /// <summary>Checks that a packet of one payload gives the payload everything up to the padding.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_SinglePayload_TakesTheRestOfThePacketBeforeTheStatedPadding()
    {
        var picture = Bytes(VideoLength, 1);

        var reads = ReadAll(Standard(Packet(AsfTestPacketLayout.SinglePayload(PacketSize), Whole(VideoNumber, true, 0, 0, picture))));

        await Assert.That(reads.Count).IsEqualTo(1);
        await Assert.That(reads[0].Data).IsEquivalentTo(picture);
    }

    /// <summary>Checks that error correction data at the start of a packet is skipped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ErrorCorrectionData_IsSkipped()
    {
        var picture = Bytes(VideoLength, 1);
        var layout = new AsfTestPacketLayout(PacketSize, true, true, false, true, 0);

        var reads = ReadAll(Standard(Packet(layout, Whole(VideoNumber, true, 0, 0, picture))));

        await Assert.That(reads.Count).IsEqualTo(1);
        await Assert.That(reads[0].Data).IsEquivalentTo(picture);
    }

    /// <summary>Checks that a packet that states its own length and no padding is read to that length.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PacketThatStatesItsLength_IsReadToThatLength()
    {
        var picture = Bytes(VideoLength, 1);
        var layout = new AsfTestPacketLayout(PacketSize, true, false, true, false, 0);

        var reads = ReadAll(Standard(Packet(layout, Whole(VideoNumber, true, 0, 0, picture))));

        await Assert.That(reads.Count).IsEqualTo(1);
        await Assert.That(reads[0].Data).IsEquivalentTo(picture);
    }

    /// <summary>Checks that a compressed payload gives an object for each sub-payload, a fixed time apart, and that an empty sub-payload gives none.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_CompressedPayload_SplitsIntoObjectsADeltaApart()
    {
        var first = Bytes(PieceLength, 1);
        var third = Bytes(PieceLength, SecondSeed);
        var layout = AsfTestPacketLayout.MultiplePayloads(PacketSize);

        var reads = ReadAll(Standard(Packet(layout, Compressed(VideoNumber, false, 0, CompressedStart, Delta, first, [], third))));

        await Assert.That(reads.Count).IsEqualTo(LastPiece);
        await Assert.That(reads[0].Time).IsEqualTo(FirstCompressedSeconds);
        await Assert.That(reads[0].Data).IsEquivalentTo(first);
        await Assert.That(reads[1].Time).IsEqualTo(ThirdCompressedSeconds);
        await Assert.That(reads[1].Data).IsEquivalentTo(third);
    }

    /// <summary>Checks that a compressed payload whose last sub-payload runs past the data keeps the whole sub-payloads before it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_CompressedPayloadCutShort_KeepsTheWholeSubPayloads()
    {
        var first = Bytes(PieceLength, 1);
        byte[] data = [PieceLength, .. first, PieceLength + 1, 1];
        var payload = PayloadWith(VideoNumber, false, 0, CompressedStart, [Delta], data);

        var reads = ReadAll(Standard(Packet(AsfTestPacketLayout.MultiplePayloads(PacketSize), payload)));

        await Assert.That(reads.Count).IsEqualTo(1);
        await Assert.That(reads[0].Data).IsEquivalentTo(first);
    }

    /// <summary>Checks that a payload with no replicated data takes the packet's send time.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoReplicatedData_TakesTheSendTime()
    {
        var picture = Bytes(VideoLength, 1);
        var layout = new AsfTestPacketLayout(PacketSize, true, false, false, true, SendMilliseconds);

        var reads = ReadAll(Standard(Packet(layout, PayloadWith(VideoNumber, true, 0, 0, [], picture))));

        await Assert.That(reads.Count).IsEqualTo(1);
        await Assert.That(reads[0].Time).IsEqualTo(SendSeconds);
        await Assert.That(reads[0].Data).IsEquivalentTo(picture);
    }

    /// <summary>Checks that a payload with replicated data of a length the specification does not allow is ignored, and the payloads after it are read.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ReplicatedDataOfAnOddLength_IgnoresThePayload()
    {
        var picture = Bytes(VideoLength, 1);
        var layout = AsfTestPacketLayout.MultiplePayloads(PacketSize);

        var reads = ReadAll(Standard(Packet(layout, PayloadWith(VideoNumber, true, 0, 0, new byte[OddReplicatedLength], Bytes(PieceLength, 0)), Whole(VideoNumber, true, 1, 0, picture))));

        await Assert.That(reads.Count).IsEqualTo(1);
        await Assert.That(reads[0].Data).IsEquivalentTo(picture);
    }

    /// <summary>Checks that payloads of stream numbers the header does not describe, and stream number 0, are ignored.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_UnknownStreamNumber_IgnoresThePayload()
    {
        var layout = AsfTestPacketLayout.MultiplePayloads(PacketSize);

        var unknown = Whole(UnknownStream, true, 0, 0, Bytes(VideoLength, 0));
        var zero = Whole(0, true, 0, 0, Bytes(VideoLength, 0));
        var compressed = Compressed(UnknownStream, false, 0, 0, Delta, Bytes(PieceLength, 0));

        var reads = ReadAll(Standard(Packet(layout, unknown, zero, compressed, Whole(VideoNumber, true, 0, 0, Bytes(VideoLength, 1)))));

        await Assert.That(reads.Count).IsEqualTo(1);
        await Assert.That(reads[0].Track).IsEqualTo(VideoTrack);
    }

    /// <summary>Checks that a payload of no bytes gives no object.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PayloadOfNoBytes_GivesNoObject()
    {
        var layout = AsfTestPacketLayout.MultiplePayloads(PacketSize);

        var reads = ReadAll(Standard(Packet(layout, Whole(VideoNumber, true, 0, 0, []), Compressed(VideoNumber, true, 1, 0, Delta, []))));

        await Assert.That(reads.Count).IsEqualTo(0);
    }

    /// <summary>Checks that a payload whose length runs past the packet is dropped, and the payloads before it are kept.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PayloadLongerThanThePacket_KeepsThePayloadsBeforeIt()
    {
        var picture = Bytes(VideoLength, 1);
        var layout = AsfTestPacketLayout.MultiplePayloads(PacketSize);
        var damaged = WithLength(Whole(VideoNumber, true, 1, 0, picture), Overrun);

        var reads = ReadAll(Standard(Packet(layout, Whole(VideoNumber, true, 0, 0, picture), damaged)));

        await Assert.That(reads.Count).IsEqualTo(1);
        await Assert.That(reads[0].Data).IsEquivalentTo(picture);
    }

    /// <summary>Checks that a payload whose replicated data length runs past the packet is dropped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ReplicatedDataLongerThanThePacket_DropsThePayload()
    {
        var layout = AsfTestPacketLayout.MultiplePayloads(PacketSize);
        var damaged = Whole(VideoNumber, true, 0, 0, Bytes(VideoLength, 1));
        damaged[PayloadLeadLength] = byte.MaxValue;

        var reads = ReadAll(Standard(Packet(layout, damaged)));

        await Assert.That(reads.Count).IsEqualTo(0);
    }
}
