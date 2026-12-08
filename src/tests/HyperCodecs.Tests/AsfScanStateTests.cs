// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using static HyperCodecs.Tests.AsfTestFiles;
using static HyperCodecs.Tests.AsfTestReads;

namespace HyperCodecs.Tests;

/// <summary>Checks that fragments of media objects are joined, that fragments which cannot be joined are dropped, and that times and durations come out right.</summary>
public sealed class AsfScanStateTests
{
    /// <summary>The track of the sound stream.</summary>
    private const int AudioTrack = 0;

    /// <summary>The track of the picture stream.</summary>
    private const int VideoTrack = 1;

    /// <summary>The bytes in a picture object that spans two payloads.</summary>
    private const int ObjectLength = 50;

    /// <summary>The bytes in the first payload of that object.</summary>
    private const int FirstPartLength = 30;

    /// <summary>The bytes in a sound object.</summary>
    private const int AudioLength = 40;

    /// <summary>The offset a payload gives when it skips bytes of the object.</summary>
    private const uint GapOffset = 40;

    /// <summary>An object number the objects of a test do not use.</summary>
    private const int OtherObject = 5;

    /// <summary>A presentation time in milliseconds.</summary>
    private const int Milliseconds = 150;

    /// <summary>The preroll of the file with one in milliseconds.</summary>
    private const int Preroll = 100;

    /// <summary>The play duration of the file with a preroll, in milliseconds.</summary>
    private const int PrerollPlay = 1100;

    /// <summary>The milliseconds a picture lasts when the extended stream properties say.</summary>
    private const int FrameMilliseconds = 40;

    /// <summary>The seconds of <see cref="FrameMilliseconds"/>.</summary>
    private const double FrameSeconds = 0.04;

    /// <summary>The seconds of <see cref="Milliseconds"/> less <see cref="Preroll"/>.</summary>
    private const double PrerolledSeconds = 0.05;

    /// <summary>The seconds a file of <see cref="PrerollPlay"/> milliseconds and <see cref="Preroll"/> milliseconds of preroll plays.</summary>
    private const double PlaySeconds = 1.0;

    /// <summary>The seconds a sound object of <see cref="AudioLength"/> bytes lasts at the stream's rate.</summary>
    private const double AudioSeconds = (double)AudioLength / BytesPerSecond;

    /// <summary>An object size that does not fit an int.</summary>
    private const uint HugeObject = 0x8000_0000;

    /// <summary>The seed of a second block of bytes.</summary>
    private const int SecondSeed = 70;

    /// <summary>The objects two payloads of different streams give.</summary>
    private const int Pair = 2;

    /// <summary>The largest difference allowed between expected and read seconds.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The layout of the packets of these tests.</summary>
    private static readonly AsfTestPacketLayout Layout = AsfTestPacketLayout.MultiplePayloads(PacketSize);

    /// <summary>Checks that the fragments of an object in different packets are joined in order, with another stream's object between them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ObjectInTwoPackets_JoinsTheFragmentsAroundAnotherObject()
    {
        var picture = Bytes(ObjectLength, 1);
        var sound = Bytes(AudioLength, SecondSeed);
        var first = Packet(Layout, Payload(VideoNumber, true, 0, 0, ObjectLength, Milliseconds, picture[..FirstPartLength]));
        var second = Packet(Layout, Whole(AudioNumber, false, 0, 0, sound), Payload(VideoNumber, true, 0, FirstPartLength, ObjectLength, Milliseconds, picture[FirstPartLength..]));

        var reads = ReadAll(Standard(first, second));

        await Assert.That(reads.Count).IsEqualTo(Pair);
        await Assert.That(reads[0].Track).IsEqualTo(VideoTrack);
        await Assert.That(reads[0].Data).IsEquivalentTo(picture);
        await Assert.That(reads[0].IsKey).IsTrue();
        await Assert.That(reads[1].Track).IsEqualTo(AudioTrack);
        await Assert.That(reads[1].Data).IsEquivalentTo(sound);
    }

    /// <summary>Checks that an object whose next fragment skips bytes is dropped, and so is the stray fragment.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_FragmentThatSkipsBytes_DropsTheObject()
    {
        var picture = Bytes(ObjectLength, 1);
        var first = Packet(Layout, Payload(VideoNumber, true, 0, 0, ObjectLength, 0, picture[..FirstPartLength]));
        var second = Packet(Layout, Payload(VideoNumber, true, 0, GapOffset, ObjectLength, 0, picture[(int)GapOffset..]));

        var reads = ReadAll(Standard(first, second));

        await Assert.That(reads.Count).IsEqualTo(0);
    }

    /// <summary>Checks that an object which is not finished when the next object of its stream starts is dropped.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NewObjectBeforeTheLastIsFinished_DropsTheUnfinishedObject()
    {
        var picture = Bytes(ObjectLength, 1);
        var next = Bytes(AudioLength, SecondSeed);
        var packet = Packet(Layout, Payload(VideoNumber, true, 0, 0, ObjectLength, 0, picture[..FirstPartLength]), Whole(VideoNumber, true, 1, 0, next));

        var reads = ReadAll(Standard(packet));

        await Assert.That(reads.Count).IsEqualTo(1);
        await Assert.That(reads[0].Data).IsEquivalentTo(next);
    }

    /// <summary>Checks that a fragment of another object number, or of an object of another size, does not join the open object.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_FragmentOfAnotherObject_DoesNotJoinTheOpenObject()
    {
        var picture = Bytes(ObjectLength, 1);
        var open = Payload(VideoNumber, true, 0, 0, ObjectLength, 0, picture[..FirstPartLength]);
        var otherNumber = Payload(VideoNumber, true, OtherObject, FirstPartLength, ObjectLength, 0, picture[FirstPartLength..]);
        var otherSize = Payload(VideoNumber, true, 0, FirstPartLength, ObjectLength + 1, 0, picture[FirstPartLength..]);

        var reads = ReadAll(Standard(Packet(Layout, open, otherNumber, otherSize)));

        await Assert.That(reads.Count).IsEqualTo(0);
    }

    /// <summary>Checks that an object that ends the file unfinished is not given.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ObjectMissingItsLastFragment_IsNotGiven()
    {
        var picture = Bytes(ObjectLength, 1);

        var reads = ReadAll(Standard(Packet(Layout, Payload(VideoNumber, true, 0, 0, ObjectLength, 0, picture[..FirstPartLength]))));

        await Assert.That(reads.Count).IsEqualTo(0);
    }

    /// <summary>Checks that payloads that do not fit the object they name are dropped: an empty object, a payload past the object's end, and an object too big for an int.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_PayloadThatDoesNotFitItsObject_IsDropped()
    {
        var picture = Bytes(FirstPartLength, 1);
        var empty = Payload(VideoNumber, true, 0, 0, 0, 0, picture);
        var pastEnd = Payload(VideoNumber, true, 1, 0, FirstPartLength - 1, 0, picture);
        var huge = PayloadWith(VideoNumber, true, OtherObject, 0, new AsfTestWriter().AppendDoubleWord(HugeObject).AppendDoubleWord(0).ToArray(), picture);

        var reads = ReadAll(Standard(Packet(Layout, empty, pastEnd, huge)));

        await Assert.That(reads.Count).IsEqualTo(0);
    }

    /// <summary>Checks that the preroll is taken off presentation times and off the play duration.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_FileWithPreroll_TakesItOffTimesAndDuration()
    {
        var header = Header(FileProperties(PrerollPlay, Preroll, PacketSize, PacketSize), AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, []));
        var file = Join(header, DataObject(Packet(Layout, Whole(AudioNumber, true, 0, Milliseconds, Bytes(AudioLength, 0)))));

        using var container = Open(file);
        var reads = ReadAll(container);

        await Assert.That(container.Duration.TotalSeconds).IsEqualTo(PlaySeconds).Within(Tolerance);
        await Assert.That(reads[0].Time).IsEqualTo(PrerolledSeconds).Within(Tolerance);
    }

    /// <summary>Checks that an object lasts the average frame time the extended stream properties give, and a sound object lasts its bytes at the stream's byte rate.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ExtendedStreamProperties_GiveTheDurationOfAnObject()
    {
        var header = StandardHeader(HeaderExtension(ExtendedStream(VideoNumber, FrameMilliseconds)));
        var packet = Packet(Layout, Whole(VideoNumber, true, 0, 0, Bytes(AudioLength, 0)), Whole(AudioNumber, true, 0, 0, Bytes(AudioLength, 0)));

        var reads = ReadAll(Join(header, DataObject(packet)));

        await Assert.That(reads[0].Duration).IsEqualTo(FrameSeconds).Within(Tolerance);
        await Assert.That(reads[1].Duration).IsEqualTo(AudioSeconds).Within(Tolerance);
    }
}
