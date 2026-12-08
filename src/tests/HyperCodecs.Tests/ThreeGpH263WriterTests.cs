// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using HyperCodecs.Mp4;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks the H.263 sample mapping, timing and ISO box lengths of authored 3GP files.</summary>
public sealed class ThreeGpH263WriterTests
{
    /// <summary>The sub-QCIF test picture width.</summary>
    private const int Width = 128;

    /// <summary>The sub-QCIF test picture height.</summary>
    private const int Height = 96;

    /// <summary>The H.263 standard clock numerator.</summary>
    private const uint Clock = 30_000;

    /// <summary>The ticks in one H.263 picture clock interval.</summary>
    private const uint PictureTicks = 1_001;

    /// <summary>The ticks when one coded picture is omitted from display.</summary>
    private const uint TwoPictureTicks = PictureTicks + PictureTicks;

    /// <summary>The Annex X level used by the test sequence.</summary>
    private const byte Level = 30;

    /// <summary>The quantizer for the flat source pictures.</summary>
    private const int Quantizer = 8;

    /// <summary>A track that can carry the test pictures.</summary>
    private static readonly H263ThreeGpTrack Track = new(Width, Height, Clock, 0, Level);

    /// <summary>Reads the authored file normally, checking its packet bytes, configuration, clocks and sync seek.</summary>
    /// <param name="cancellationToken">Cancels authoring.</param>
    /// <returns>The packet and timing assertions.</returns>
    /// <exception cref="InvalidOperationException">The 3GP file was not recognized.</exception>
    [Test]
    public async Task Write_MixedPictures_PreservesPacketsTimesAndSync(CancellationToken cancellationToken)
    {
        var encoder = new H263Encoder(Width, Height, Quantizer);
        var frame = new VideoFrame(Width, Height, 0);
        var first = EncodePicture(encoder, frame, true, PictureTicks, cancellationToken);
        var middle = EncodePicture(encoder, frame, false, TwoPictureTicks, cancellationToken);
        var last = EncodePicture(encoder, frame, true, TwoPictureTicks, cancellationToken);
        H263ThreeGpSample[] samples = [first, middle, last];
        var bytes = new ArrayBufferWriter<byte>();
        ThreeGpH263Writer.Write(Track, samples, bytes, cancellationToken);

        await using var stream = new MemoryStream(bytes.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(stream) ?? throw new InvalidOperationException("The 3GP file was not recognized.");
        var track = container.Tracks.Single();
        await Assert.That(track.Codec).IsEqualTo(MediaCodec.H263);
        await Assert.That(track.Width).IsEqualTo(Width);
        await Assert.That(track.Height).IsEqualTo(Height);
        await Assert.That(track.Configuration.Span.SequenceEqual<byte>([0, 0, 0, 0, 0, Level, 0])).IsTrue();
        var packet = new MediaPacket();
        uint start = 0;
        foreach (var sample in samples)
        {
            await Assert.That(container.ReadPacket(packet)).IsTrue();
            await Assert.That(packet.Data.SequenceEqual(sample.Data.Span)).IsTrue();
            await Assert.That(packet.IsKey).IsEqualTo(sample.IsSync);
            await Assert.That(packet.Time).IsEqualTo((double)start / Clock);
            await Assert.That(packet.Duration).IsEqualTo((double)sample.Duration / Clock);
            start += sample.Duration;
        }

        await Assert.That(container.ReadPacket(packet)).IsFalse();
        await Assert.That(container.Seek(container.Duration)).IsTrue();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey && packet.Data.SequenceEqual(last.Data.Span)).IsTrue();
    }

    /// <summary>Checks the compact constant-size index and the wide encoding of a duration reserved in version zero.</summary>
    /// <param name="cancellationToken">Cancels authoring.</param>
    /// <returns>The box and key-frame assertions.</returns>
    /// <exception cref="InvalidOperationException">The 3GP file was not recognized.</exception>
    [Test]
    public async Task Write_UniformSamplesAndReservedNarrowTime_UsesWideMovieHeader(CancellationToken cancellationToken)
    {
        var encoder = new H263Encoder(Width, Height, Quantizer);
        var picture = EncodePicture(encoder, new(Width, Height, 0), true, uint.MaxValue, cancellationToken);
        var output = new ArrayBufferWriter<byte>();
        ThreeGpH263Writer.Write(Track, [picture], output, cancellationToken);
        var bytes = output.WrittenSpan;
        var located = Mp4Boxes.TryFind(bytes, 0, bytes.Length, Mp4Boxes.Moov, out var movie)
            && Mp4Boxes.TryFind(bytes, movie.Start, movie.End, Mp4Boxes.Mvhd, out var header)
            && bytes[header.Start] == 1;
        await Assert.That(located).IsTrue();

        await using var stream = new MemoryStream(output.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(stream) ?? throw new InvalidOperationException("The 3GP file was not recognized.");
        var packet = new MediaPacket();
        await Assert.That(container.Duration).IsEqualTo(TimeSpan.FromSeconds((double)uint.MaxValue / Clock));
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        await Assert.That(packet.IsKey && packet.Data.SequenceEqual(picture.Data.Span)).IsTrue();
        await Assert.That(packet.Duration).IsEqualTo((double)uint.MaxValue / Clock);
    }

    /// <summary>Checks large media sizes and offsets without allocating a multi-gigabyte file.</summary>
    /// <returns>The extended-header and offset-width assertions.</returns>
    [Test]
    public async Task Measure_LargeMetadataAndData_SelectsWideFields()
    {
        var statistics = new ThreeGpSampleStatistics(int.MaxValue, int.MaxValue, 1, 0, uint.MaxValue, uint.MaxValue);
        var layout = ThreeGpMovieLayout.Measure(in statistics);
        var output = new ArrayBufferWriter<byte>();
        Mp4BoxOutput.WriteHeader(output, Mp4Boxes.Mdat, statistics.MediaBytes);
        var header = output.WrittenSpan;
        var headerLength = header.Length;
        var marker = BinaryPrimitives.ReadUInt32BigEndian(header);
        var size = BinaryPrimitives.ReadUInt64BigEndian(header[Mp4Boxes.HeaderSize..]);
        await Assert.That(layout.WideOffset).IsTrue();
        await Assert.That(layout.ChunkOffset).IsGreaterThan(uint.MaxValue);
        await Assert.That(headerLength).IsEqualTo(Mp4Boxes.LargeHeaderSize);
        await Assert.That(marker).IsEqualTo(1U);
        await Assert.That(size).IsEqualTo(statistics.MediaBytes + Mp4Boxes.LargeHeaderSize);
    }

    /// <summary>Checks that an invalid sample or level is rejected before the file is started.</summary>
    /// <param name="cancellationToken">Cancels authoring.</param>
    /// <returns>The argument and output assertions.</returns>
    [Test]
    public async Task Write_InvalidSampleOrTrack_LeavesDestinationUnchanged(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => ThreeGpH263Writer.Write(Track, [new(default, PictureTicks, true)], output, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(() => ThreeGpH263Writer.Write(Track with { Level = 0 }, [], output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that a track without samples is refused.</summary>
    /// <param name="cancellationToken">Cancels authoring.</param>
    /// <returns>The argument assertion.</returns>
    [Test]
    public async Task Write_NoSamples_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => ThreeGpH263Writer.Write(Track, [], output, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that a sample with no duration is refused even when it has a picture header.</summary>
    /// <param name="cancellationToken">Cancels authoring.</param>
    /// <returns>The argument assertion.</returns>
    [Test]
    public async Task Write_SampleWithoutADuration_ThrowsArgumentException(CancellationToken cancellationToken)
    {
        var picture = Picture(cancellationToken);
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => ThreeGpH263Writer.Write(Track, [new(picture.Data, 0, true)], output, cancellationToken)).Throws<ArgumentException>();
    }

    /// <summary>Checks that every Annex X level accepts a picture inside its limit.</summary>
    /// <param name="level">The level.</param>
    /// <param name="width">The widest picture the level allows.</param>
    /// <param name="height">The tallest picture the level allows.</param>
    /// <param name="cancellationToken">Cancels authoring.</param>
    /// <returns>The assertion that a file was written.</returns>
    [Test]
    [Arguments((byte)10, 176, 144)]
    [Arguments((byte)20, 352, 288)]
    [Arguments((byte)30, 352, 288)]
    [Arguments((byte)40, 352, 288)]
    [Arguments((byte)45, 176, 144)]
    [Arguments((byte)50, 352, 288)]
    [Arguments((byte)60, 720, 288)]
    [Arguments((byte)70, 720, 576)]
    public async Task Write_PictureInsideTheLevelLimit_WritesTheFile(byte level, int width, int height, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        ThreeGpH263Writer.Write(new(width, height, Clock, 0, level), [Picture(cancellationToken)], output, cancellationToken);
        await Assert.That(output.WrittenCount).IsGreaterThan(0);
    }

    /// <summary>Checks that a picture wider or taller than its level allows is refused.</summary>
    /// <param name="level">The level.</param>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <param name="cancellationToken">Cancels authoring.</param>
    /// <returns>The argument assertion.</returns>
    [Test]
    [Arguments((byte)30, 353, 288)]
    [Arguments((byte)40, 352, 289)]
    [Arguments((byte)45, 177, 144)]
    [Arguments((byte)50, 353, 288)]
    [Arguments((byte)10, 177, 144)]
    [Arguments((byte)10, 176, 145)]
    [Arguments((byte)20, 353, 288)]
    [Arguments((byte)60, 721, 288)]
    [Arguments((byte)70, 720, 577)]
    public async Task Write_PictureBeyondTheLevelLimit_ThrowsArgumentOutOfRange(byte level, int width, int height, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => ThreeGpH263Writer.Write(new(width, height, Clock, 0, level), [Picture(cancellationToken)], output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that a level the standard does not define is refused.</summary>
    /// <param name="level">The level.</param>
    /// <param name="cancellationToken">Cancels authoring.</param>
    /// <returns>The argument assertion.</returns>
    [Test]
    [Arguments((byte)5)]
    [Arguments((byte)15)]
    [Arguments((byte)25)]
    [Arguments((byte)35)]
    [Arguments((byte)46)]
    [Arguments((byte)55)]
    [Arguments((byte)65)]
    [Arguments((byte)71)]
    [Arguments(byte.MaxValue)]
    public async Task Write_UndefinedLevel_ThrowsArgumentOutOfRange(byte level, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => ThreeGpH263Writer.Write(Track with { Level = level }, [Picture(cancellationToken)], output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks that a layout with a wide chunk offset writes a 64 bit chunk offset box.</summary>
    /// <param name="cancellationToken">Cancels authoring.</param>
    /// <returns>The box type assertion.</returns>
    [Test]
    public async Task Write_WideLayout_WritesA64BitChunkOffsetBox(CancellationToken cancellationToken)
    {
        var picture = Picture(cancellationToken);
        var statistics = new ThreeGpSampleStatistics(1, 1, 1, picture.Data.Length, PictureTicks, (ulong)picture.Data.Length);
        var layout = new ThreeGpMovieLayout(0, 0, 0, 0, 0, uint.MaxValue + 1UL, true);
        var output = new ArrayBufferWriter<byte>();
        ThreeGpH263SampleTable.Write(output, in Track, [picture], in statistics, in layout, cancellationToken);
        await Assert.That(output.WrittenSpan.IndexOf("co64"u8)).IsGreaterThanOrEqualTo(0);
        await Assert.That(output.WrittenSpan.IndexOf("stco"u8)).IsEqualTo(-1);
    }

    /// <summary>Encodes a picture that opens a prediction chain.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The sample.</returns>
    private static H263ThreeGpSample Picture(CancellationToken cancellationToken) =>
        EncodePicture(new(Width, Height, Quantizer), new(Width, Height, 0), true, PictureTicks, cancellationToken);

    /// <summary>Encodes a complete picture and captures the encoder's sync decision.</summary>
    /// <param name="encoder">The stateful H.263 encoder.</param>
    /// <param name="frame">The source picture.</param>
    /// <param name="forceIntra">Whether to start a new prediction chain.</param>
    /// <param name="duration">The sample duration in clock units.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The 3GP sample.</returns>
    private static H263ThreeGpSample EncodePicture(H263Encoder encoder, VideoFrame frame, bool forceIntra, uint duration, CancellationToken cancellationToken)
    {
        var bytes = new ArrayBufferWriter<byte>();
        var sync = encoder.Encode(frame, forceIntra, bytes, cancellationToken);
        return new(bytes.WrittenMemory, duration, sync);
    }
}
