// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.Asf;
using static HyperCodecs.Tests.AsfTestFiles;
using static HyperCodecs.Tests.AsfTestReads;

namespace HyperCodecs.Tests;

/// <summary>Checks that the extended stream properties in a header extension object give the duration of a picture, and that damaged extension objects are skipped.</summary>
public sealed class AsfHeaderExtensionReaderTests
{
    /// <summary>The bytes of a picture object.</summary>
    private const int PictureLength = 20;

    /// <summary>The milliseconds a picture lasts in the extended stream properties.</summary>
    private const int FrameMilliseconds = 40;

    /// <summary>The seconds of <see cref="FrameMilliseconds"/>.</summary>
    private const double FrameSeconds = 0.04;

    /// <summary>The largest difference allowed between expected and read seconds.</summary>
    private const double Tolerance = 1e-9;

    /// <summary>The bytes of an extension object's data that are too short for its fixed part.</summary>
    private const int ShortExtension = 10;

    /// <summary>The bytes of an extended stream properties object's data that are too short for its fields.</summary>
    private const int ShortExtended = 20;

    /// <summary>A stream number past the last stream number.</summary>
    private const int NumberPastTheLast = 128;

    /// <summary>The offset of the sub-object size in a header extension object.</summary>
    private const int DataSizeAt = 24 + 18;

    /// <summary>The size an unknown object inside the extension claims, which is more than the extension holds.</summary>
    private const int ClaimedSize = 5000;

    /// <summary>The identifier of an object this library does not read.</summary>
    private static readonly Guid Unknown = new("D6E229D4-35DA-11D1-9034-00A0C90349BE");

    /// <summary>Checks that the duration is the frame time of the stream that the extended properties name, wherever the extension lies in the header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ExtensionBeforeTheStreams_GivesTheFrameTime()
    {
        var header = Header(
            FileProperties(StandardPlayMilliseconds),
            HeaderExtension(AsfTestWriter.Object(Unknown, new byte[ShortExtension]), ExtendedStream(VideoNumber, FrameMilliseconds)),
            AudioStream(AudioNumber, PcmTag, 1, SampleRate, BytesPerSecond, []),
            VideoStream(VideoNumber, "MJPG", PictureSize, PictureSize, []));

        await Assert.That(DurationOfPicture(header)).IsEqualTo(FrameSeconds).Within(Tolerance);
    }

    /// <summary>Checks that extension objects and sub-objects that are too short, or name no stream, leave the duration unknown.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_DamagedOrUnusableExtensions_LeaveTheDurationUnknown()
    {
        var shortExtension = AsfTestWriter.Object(AsfGuids.HeaderExtension, new byte[ShortExtension]);
        var shortExtended = HeaderExtension(AsfTestWriter.Object(AsfGuids.ExtendedStreamProperties, new byte[ShortExtended]));
        var numberZero = HeaderExtension(ExtendedStream(0, FrameMilliseconds));
        var numberPastTheLast = HeaderExtension(ExtendedStream(NumberPastTheLast, FrameMilliseconds));
        var noChildren = WithDoubleWord(HeaderExtension(ExtendedStream(VideoNumber, FrameMilliseconds)), DataSizeAt, 0);
        var runaway = HeaderExtension(new AsfTestWriter().ObjectHeader(Unknown, ClaimedSize).ToArray());
        var runawayBeforeThePicture = HeaderExtension(new AsfTestWriter().ObjectHeader(Unknown, ClaimedSize).ToArray(), ExtendedStream(VideoNumber, FrameMilliseconds));

        foreach (var extension in new[] { shortExtension, shortExtended, numberZero, numberPastTheLast, noChildren, runaway, runawayBeforeThePicture })
        {
            await Assert.That(DurationOfPicture(StandardHeader(extension))).IsEqualTo(0);
        }
    }

    /// <summary>Opens a file with a header, and gives the duration of its picture object.</summary>
    /// <param name="header">The header object.</param>
    /// <returns>The duration in seconds.</returns>
    private static double DurationOfPicture(byte[] header)
    {
        var packet = Packet(AsfTestPacketLayout.MultiplePayloads(PacketSize), Whole(VideoNumber, true, 0, 0, Bytes(PictureLength, 0)));

        return ReadAll(Join(header, DataObject(packet)))[0].Duration;
    }
}
