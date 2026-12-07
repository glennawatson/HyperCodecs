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
