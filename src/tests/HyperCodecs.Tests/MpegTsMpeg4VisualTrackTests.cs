// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.MpegTs;

namespace HyperCodecs.Tests;

/// <summary>Tests the MPEG-4 Part 2 video track of <see cref="MpegTsContainer"/>.</summary>
public sealed class MpegTsMpeg4VisualTrackTests
{
    /// <summary>The stream type of MPEG-4 Part 2 video.</summary>
    private const int Mpeg4Visual = 0x10;

    /// <summary>The presentation time stamp of the first picture, in ticks of the 90 kHz clock.</summary>
    private const long FirstTicks = 90_000;

    /// <summary>The ticks between pictures.</summary>
    private const long PictureTicks = 3_000;

    /// <summary>The ticks from the first picture to an empty one between the pictures.</summary>
    private const long HalfPictureTicks = 1_500;

    /// <summary>The ticks in a second.</summary>
    private const double ClockFrequency = 90_000;

    /// <summary>The most a packet time may differ from the time its time stamp stands for.</summary>
    private const double Tolerance = 0.000001;

    /// <summary>The width of the layer.</summary>
    private const int Width = 48;

    /// <summary>The height of the layer.</summary>
    private const int Height = 32;

    /// <summary>Checks that pictures give packets with their times and key flags, and the layer gives the track.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_Mpeg4Pictures_GiveTheTrackAndPackets()
    {
        var layer = new Mpeg4TestLayer { Width = Width, Height = Height };
        var intra = Join(layer.ToBytes(), new Mpeg4TestPlane().Begin(layer).ToArray());
        var predicted = new Mpeg4TestPlane { Type = Mpeg4TestPlane.Predicted }.Begin(layer).ToArray();
        var file = MpegTsTestStreams.Join(
            MpegTsTestStreams.Association(),
            MpegTsTestStreams.Map(new MpegTsTestStream(Mpeg4Visual, MpegTsTestStreams.FirstPacketIdentifier)),
            Picture(intra, FirstTicks, true),
            Picture([], FirstTicks + HalfPictureTicks, false),
            Picture(predicted, FirstTicks + PictureTicks, false),
            Picture(predicted, null, false));

        using var container = MpegTsContainer.TryOpen(new MemoryStream(file));

        await Assert.That(container).IsNotNull();
        var track = Required.Value(container).Tracks[0];
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.Mpeg4Visual);
        await Assert.That(track.Width).IsEqualTo(Width);
        await Assert.That(track.Height).IsEqualTo(Height);
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsTrue();
        await Assert.That(packet.Time).IsEqualTo(0);
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey).IsFalse();
        await Assert.That(Math.Abs(packet.Time - (PictureTicks / ClockFrequency))).IsLessThan(Tolerance);
    }

    /// <summary>Checks that a stream whose pictures have no layer header gives no track.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_PicturesWithoutALayerHeader_GiveNoTrack()
    {
        var layer = new Mpeg4TestLayer();
        var file = MpegTsTestStreams.Join(
            MpegTsTestStreams.Association(),
            MpegTsTestStreams.Map(new MpegTsTestStream(Mpeg4Visual, MpegTsTestStreams.FirstPacketIdentifier)),
            Picture(new Mpeg4TestPlane().Begin(layer).ToArray(), FirstTicks, true));

        await Assert.That(MpegTsContainer.TryOpen(new MemoryStream(file))).IsNull();
    }

    /// <summary>Checks that a layer that uses a tool outside the supported profiles does not open.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryOpen_UnsupportedLayer_GivesNoContainer()
    {
        var file = MpegTsTestStreams.Join(
            MpegTsTestStreams.Association(),
            MpegTsTestStreams.Map(new MpegTsTestStream(Mpeg4Visual, MpegTsTestStreams.FirstPacketIdentifier)),
            Picture(new Mpeg4TestLayer { Shape = 1 }.ToBytes(), FirstTicks, true));

        await Assert.That(MpegTsContainer.TryOpen(new MemoryStream(file))).IsNull();
    }

    /// <summary>Joins arrays of bytes.</summary>
    /// <param name="first">The first bytes.</param>
    /// <param name="second">The second bytes.</param>
    /// <returns>The bytes, joined.</returns>
    private static byte[] Join(byte[] first, byte[] second) => [.. first, .. second];

    /// <summary>Makes the transport packets of one picture in one PES packet.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="ticks">The presentation time stamp, or <see langword="null"/> for none.</param>
    /// <param name="randomAccess">Whether the picture is a random access point.</param>
    /// <returns>The packets.</returns>
    private static byte[] Picture(byte[] picture, long? ticks, bool randomAccess) =>
        MpegTsTestStreams.Split(MpegTsTestStreams.FirstPacketIdentifier, MpegTsTestStreams.PacketizedElementaryStream(MpegTsTestStreams.VideoStreamIdentifier, ticks, picture), randomAccess);
}
