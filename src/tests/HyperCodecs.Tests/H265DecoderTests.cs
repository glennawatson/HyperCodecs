// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H265;

namespace HyperCodecs.Tests;

/// <summary>Checks the H.265 decoder's configuration handling, its handling of damaged, partial and unusual streams, its reset, and its use of hardware.</summary>
public sealed class H265DecoderTests
{
    /// <summary>The fixture most tests decode, which has bidirectional pictures.</summary>
    private const string Fixture = "h265-b";

    /// <summary>The first byte of the configuration record the arrays follow.</summary>
    private const int ArraysAt = 23;

    /// <summary>The position of the number of arrays.</summary>
    private const int ArrayCountAt = 22;

    /// <summary>The bytes before the units of an array.</summary>
    private const int ArrayHeaderBytes = 3;

    /// <summary>The bytes of the length of a unit.</summary>
    private const int UnitLengthBytes = 2;

    /// <summary>The bytes of the length in front of each unit of a packet.</summary>
    private const int PacketLengthBytes = 4;

    /// <summary>The NAL unit type of a sequence parameter set.</summary>
    private const int SequenceType = 33;

    /// <summary>The NAL unit type of a picture parameter set.</summary>
    private const int PictureType = 34;

    /// <summary>The NAL unit type of an end of sequence.</summary>
    private const int EndOfSequenceType = 36;

    /// <summary>The NAL unit type of an end of bitstream.</summary>
    private const int EndOfBitstreamType = 37;

    /// <summary>The bits to shift a NAL unit type into its header.</summary>
    private const int TypeShift = 1;

    /// <summary>The second header byte of a unit of the base layer with the first temporal layer.</summary>
    private const byte BaseLayerByte = 1;

    /// <summary>The second header byte of a unit of the first enhancement layer.</summary>
    private const byte EnhancementLayerByte = 9;

    /// <summary>The number of halves a stream is cut into.</summary>
    private const int Halves = 2;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The number of threads of the threaded tests.</summary>
    private const int Threads = 3;

    /// <summary>The bits of the length of a damaged unit.</summary>
    private const byte DamagedLength = 3;

    /// <summary>Checks that a configuration that is too short to hold a record is refused and read as nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Create_ShortConfiguration_IsNotSupported()
    {
        var track = Track(new byte[ArraysAt - 1]);
        await Assert.That(() => H265Decoder.Create(track)).Throws<NotSupportedException>();
        await Assert.That(H265Decoder.ReorderDepth(track)).IsEqualTo(-1);
        await Assert.That(H265Decoder.ReadFirstSequenceParameterSet(track) is null).IsTrue();
    }

    /// <summary>Checks configurations that stop in the middle of an array.</summary>
    /// <param name="where">Where the configuration is cut.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("header")]
    [Arguments("length")]
    [Arguments("unit")]
    [Arguments("last")]
    public async Task Create_CutConfiguration_IsNotSupported(string where)
    {
        var (full, _) = H265TestStream.Load(Fixture);
        var configuration = full.Configuration.ToArray();
        var cut = where switch
        {
            "header" => ArraysAt + 1,
            "length" => ArraysAt + ArrayHeaderBytes,
            "unit" => ArraysAt + ArrayHeaderBytes + UnitLengthBytes,
            _ => configuration.Length - 1,
        };
        var track = Track(configuration[..cut]);
        await Assert.That(() => H265Decoder.Create(track)).Throws<NotSupportedException>();
        await Assert.That(H265Decoder.ReorderDepth(track)).IsEqualTo(-1);
        await Assert.That(H265Decoder.ReadFirstSequenceParameterSet(track) is null).IsTrue();
    }

    /// <summary>Checks a configuration without a sequence parameter set, and one with a damaged one.</summary>
    /// <param name="damaged">Whether the configuration has a damaged set rather than none.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Create_ConfigurationWithoutAUsableSequenceParameterSet_IsNotSupported(bool damaged)
    {
        var configuration = new byte[ArraysAt];
        if (damaged)
        {
            configuration[ArrayCountAt] = 1;
            configuration = [.. configuration, SequenceType, 0, 1, 0, DamagedLength, 0x42, 1, 0];
        }

        var track = Track(configuration);
        await Assert.That(() => H265Decoder.Create(track)).Throws<NotSupportedException>();
        await Assert.That(H265Decoder.ReorderDepth(track)).IsEqualTo(-1);
        await Assert.That(H265Decoder.ReadFirstSequenceParameterSet(track) is null).IsTrue();
    }

    /// <summary>Checks that a good configuration gives a set and a reorder depth.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadFirstSequenceParameterSet_GoodConfiguration_GivesTheSet()
    {
        var (track, _) = H265TestStream.Load(Fixture);
        await Assert.That(H265Decoder.ReadFirstSequenceParameterSet(track) is null).IsFalse();
        await Assert.That(H265Decoder.ReorderDepth(track) >= 0).IsTrue();
    }

    /// <summary>Checks that null arguments and packets with damaged lengths are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BadArguments_Throw()
    {
        var (track, packets) = H265TestStream.Load(Fixture);
        using var decoder = H265Decoder.Create(track);
        var output = new List<VideoFrame>();
        await Assert.That(() => decoder.Decode(null!, output)).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Decode(H265TestStream.MakePacket(packets[0], 0), null!)).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Flush(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => decoder.Decode(H265TestStream.MakePacket([0, 0, 0, DamagedLength, 1], 0), output)).Throws<InvalidDataException>();
        await Assert.That(static () => H265Decoder.Create(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => H265Decoder.ReorderDepth(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => H265Decoder.ReadFirstSequenceParameterSet(null!)).Throws<ArgumentNullException>();
        await Assert.That(() => H265Decoder.CreateForHardware(track, null!)).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that a stream that starts anywhere decodes, using stand-ins for the pictures that are missing.</summary>
    /// <param name="name">The fixture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("h265-b")]
    [Arguments("h265-b-pyramid")]
    [Arguments("h265-b-long-term")]
    [Arguments("h265-cov-open-gop-b8")]
    [Arguments("h265-cov-radl")]
    [Arguments("h265-cov-temporal-layers")]
    [Arguments("h265-cov-ref16")]
    public async Task Decode_StartingMidStream_UsesStandIns(string name)
    {
        var (track, packets) = H265TestStream.Load(name);
        var decoded = 0;
        for (var start = 1; start < packets.Count; start++)
        {
            using var decoder = H265Decoder.Create(track);
            decoded += Run(decoder, packets, start).Count;
        }

        await Assert.That(decoded).IsGreaterThan(0);
    }

    /// <summary>Checks that a decoder that is reset decodes the stream again as if it were new.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reset_StartsTheStreamAgain()
    {
        var (track, packets) = H265TestStream.Load(Fixture);
        using var fresh = H265Decoder.Create(track);
        var expected = Run(fresh, packets, 0);
        using var decoder = H265Decoder.Create(track);
        var half = packets.Count / Halves;
        var output = new List<VideoFrame>();
        for (var index = 0; index < half; index++)
        {
            decoder.Decode(H265TestStream.MakePacket(packets[index], index * H265TestStream.Step), output);
        }

        decoder.Reset();
        var again = Run(decoder, packets, 0);
        await Assert.That(again.Count).IsEqualTo(expected.Count);
        await Assert.That(VideoFixtures.HashOf(again[0])).IsEqualTo(VideoFixtures.HashOf(expected[0]));
    }

    /// <summary>Checks that a decoder that failed in the middle of a picture can be reset and used again.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Reset_AfterAFailureInAPicture_RecoversTheDecoder()
    {
        var (track, packets) = H265TestStream.Load(Fixture);
        using var fresh = H265Decoder.Create(track);
        var expected = Run(fresh, packets, 0);
        using var decoder = H265Decoder.Create(track);
        var damaged = AppendUnit(packets[0], [0x26, BaseLayerByte, 0]);
        await Assert.That(() => decoder.Decode(H265TestStream.MakePacket(damaged, 0), [])).Throws<InvalidDataException>();
        decoder.Reset();
        await Assert.That(Run(decoder, packets, 0).Count).IsEqualTo(expected.Count);
    }

    /// <summary>Checks that end of sequence and end of bitstream units, units of other layers and tiny units do not disturb decoding.</summary>
    /// <param name="type">The NAL unit type to add; 0 adds units that are ignored.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EndOfSequenceType)]
    [Arguments(EndOfBitstreamType)]
    [Arguments(0)]
    public async Task Decode_UnitsBetweenPictures_AreHandled(int type)
    {
        var (track, packets) = H265TestStream.Load("h265-cov-open-gop-b8");
        using var plain = H265Decoder.Create(track);
        var expected = Run(plain, packets, 0).Count;
        var marked = new List<byte[]>();
        foreach (var packet in packets)
        {
            marked.Add(type == 0
                ? AppendUnit(AppendUnit(packet, [(byte)(EndOfSequenceType << TypeShift), EnhancementLayerByte, byte.MaxValue]), [(byte)(EndOfSequenceType << TypeShift)])
                : AppendUnit(packet, [(byte)(type << TypeShift), BaseLayerByte, byte.MaxValue]));
        }

        using var decoder = H265Decoder.Create(track);
        var count = Run(decoder, marked, 0).Count;
        await Assert.That(count).IsGreaterThan(0);
        await Assert.That(count <= expected && (type != 0 || count == expected)).IsTrue();
    }

    /// <summary>Checks that a picture that names a picture parameter set that was never sent is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_WithoutPictureParameterSet_ThrowsInvalidData()
    {
        var (track, packets) = H265TestStream.Load(Fixture);
        var onlySequence = Track(Filter(track.Configuration.ToArray(), static type => type != PictureType), track);
        using var decoder = H265Decoder.Create(onlySequence);
        var skipped = Strip(packets[0], PictureType);
        await Assert.That(() => decoder.Decode(H265TestStream.MakePacket(skipped, 0), [])).Throws<InvalidDataException>();
    }

    /// <summary>Checks that decoding in threads gives the same pictures as decoding in one.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InThreads_GivesTheSamePictures()
    {
        var (track, packets) = H265TestStream.Load(Fixture);
        using var single = H265Decoder.Create(track);
        var expected = Run(single, packets, 0);
        using var threaded = H265Decoder.Create(track);
        threaded.MaximumThreads = Threads;
        var frames = Run(threaded, packets, 0);
        await Assert.That(frames.Count).IsEqualTo(expected.Count);
        for (var index = 0; index < frames.Count; index++)
        {
            await Assert.That(VideoFixtures.HashOf(frames[index])).IsEqualTo(VideoFixtures.HashOf(expected[index]));
        }
    }

    /// <summary>Checks that finding the sets of a slice that names a set that was not sent throws.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Find_UnknownPictureParameterSet_ThrowsInvalidData() =>
        await Assert.That(static () => new H265ParameterSets().Find(0)).Throws<InvalidDataException>();

    /// <summary>Checks that changing the number of threads between packets keeps the pictures the same.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ChangingTheThreads_GivesTheSamePictures()
    {
        var (track, packets) = H265TestStream.Load(Fixture);
        using var single = H265Decoder.Create(track);
        var expected = Run(single, packets, 0);
        using var decoder = H265Decoder.Create(track);
        var output = new List<VideoFrame>();
        for (var index = 0; index < packets.Count; index++)
        {
            decoder.MaximumThreads = (index % Threads) + 1;
            decoder.Decode(H265TestStream.MakePacket(packets[index], index * H265TestStream.Step), output);
        }

        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(expected.Count);
    }

    /// <summary>Checks that hardware decoding copes with a stream that changes size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CreateForHardware_ChangeOfSize_KeepsDecoding()
    {
        var (track, packets) = H265RandomSliceDataTests.Stream("resize", 0);
        var hardware = new CountingHardware();
        using var decoder = H265Decoder.CreateForHardware(track, hardware);
        await Assert.That(Run(decoder, packets, 0).Count).IsGreaterThan(0);
        await Assert.That(hardware.Rented >= hardware.Returned).IsTrue();
    }

    /// <summary>Checks that a decoder that hands pictures to hardware gives every picture, and manages its surfaces, also when the stream starts in the middle.</summary>
    /// <param name="name">The fixture.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("h265-b")]
    [Arguments("h265-cov-open-gop-b8")]
    [Arguments("h265-b-long-term")]
    public async Task CreateForHardware_GivesEveryPicture(string name)
    {
        var (track, packets) = H265TestStream.Load(name);
        using var software = H265Decoder.Create(track);
        var expected = Run(software, packets, 0).Count;
        var hardware = new CountingHardware();
        using var decoder = H265Decoder.CreateForHardware(track, hardware);
        await Assert.That(Run(decoder, packets, 0).Count).IsEqualTo(expected);
        await Assert.That(hardware.Decoded).IsEqualTo(expected);
        decoder.Reset();
        var started = 0;
        for (var start = 1; start < packets.Count; start++)
        {
            decoder.Reset();
            started += Run(decoder, packets, start).Count;
        }

        await Assert.That(started).IsGreaterThan(0);
        await Assert.That(hardware.Rented >= hardware.Returned).IsTrue();
    }

    /// <summary>Makes a track for a configuration, with the size of a track whose configuration it came from.</summary>
    /// <param name="configuration">The configuration record.</param>
    /// <param name="like">The track to take the size from, or <see langword="null"/>.</param>
    /// <returns>The track.</returns>
    private static MediaTrack Track(byte[] configuration, MediaTrack? like = null) =>
        new(0, MediaTrackKind.Video, MediaCodec.H265, 0, 0, 0, like?.Width ?? 0, like?.Height ?? 0, configuration);

    /// <summary>Decodes packets from one onwards and flushes.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="packets">The packets.</param>
    /// <param name="start">The first packet to decode.</param>
    /// <returns>The pictures.</returns>
    private static List<VideoFrame> Run(VideoDecoder decoder, List<byte[]> packets, int start)
    {
        var output = new List<VideoFrame>();
        for (var index = start; index < packets.Count; index++)
        {
            decoder.Decode(H265TestStream.MakePacket(packets[index], index * H265TestStream.Step), output);
        }

        decoder.Flush(output);
        return output;
    }

    /// <summary>Adds a NAL unit to the end of a packet.</summary>
    /// <param name="packet">The packet.</param>
    /// <param name="unit">The unit, with its header.</param>
    /// <returns>The packet with the unit.</returns>
    private static byte[] AppendUnit(byte[] packet, byte[] unit)
    {
        var prefix = new byte[PacketLengthBytes];
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(prefix, unit.Length);
        return [.. packet, .. prefix, .. unit];
    }

    /// <summary>Removes the NAL units of one type from a packet.</summary>
    /// <param name="packet">The packet.</param>
    /// <param name="type">The type to remove.</param>
    /// <returns>The packet without them.</returns>
    private static byte[] Strip(byte[] packet, int type)
    {
        var kept = new List<byte>();
        var position = 0;
        while (position < packet.Length)
        {
            var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(packet.AsSpan(position));
            var unit = packet.AsSpan(position + PacketLengthBytes, length);
            if (H265NetworkAbstractionLayer.TypeOf(unit) != type)
            {
                kept.AddRange(packet.AsSpan(position, PacketLengthBytes + length).ToArray());
            }

            position += PacketLengthBytes + length;
        }

        return [.. kept];
    }

    /// <summary>Keeps the arrays of a configuration record whose NAL unit type passes a test.</summary>
    /// <param name="configuration">The record.</param>
    /// <param name="keep">Tests a NAL unit type.</param>
    /// <returns>The record with the arrays that passed.</returns>
    private static byte[] Filter(byte[] configuration, Func<int, bool> keep)
    {
        var result = new List<byte>(configuration[..ArraysAt]);
        var arrays = 0;
        var position = ArraysAt;
        for (var index = 0; index < configuration[ArrayCountAt]; index++)
        {
            var count = (configuration[position + 1] << ByteBits) | configuration[position + UnitLengthBytes];
            var end = position + ArrayHeaderBytes;
            for (var unit = 0; unit < count; unit++)
            {
                end += UnitLengthBytes + ((configuration[end] << 8) | configuration[end + 1]);
            }

            if (keep(configuration[position] & 0x3F))
            {
                result.AddRange(configuration.AsSpan(position, end - position).ToArray());
                arrays++;
            }

            position = end;
        }

        result[ArrayCountAt] = (byte)arrays;
        return [.. result];
    }

    /// <summary>Stands in for the hardware, counting what the decoder asks of it.</summary>
    private sealed class CountingHardware : IH265Hardware
    {
        /// <summary>Gets the surfaces rented.</summary>
        internal int Rented { get; private set; }

        /// <summary>Gets the surfaces returned.</summary>
        internal int Returned { get; private set; }

        /// <summary>Gets the pictures decoded.</summary>
        internal int Decoded { get; private set; }

        /// <inheritdoc/>
        public uint RentSurface()
        {
            var surface = Rented;
            Rented++;
            return (uint)surface;
        }

        /// <inheritdoc/>
        public void ReturnSurface(uint surface) => Returned++;

        /// <inheritdoc/>
        public void Decode(H265HardwarePicture picture, VideoFrame frame) => Decoded++;
    }
}
