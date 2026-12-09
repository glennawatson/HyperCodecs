// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Avif;
using HyperCodecs.Video.Av1;

namespace HyperCodecs.Tests;

/// <summary>Tests native luma, timed output, and reference updates for managed AV1 video.</summary>
public sealed class Av1DecoderTests
{
    /// <summary>The neutral native gray sample and the neutral value in both display chroma planes.</summary>
    private const byte Neutral = 0x80;

    /// <summary>Checks the public factory and decodes an independent libaom lossless video stream.</summary>
    /// <param name="temporalScan">Whether the first inter frame uses an empty temporal motion scan.</param>
    /// <param name="cancellationToken">Cancels decoding and validation.</param>
    /// <returns>The asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The test track did not open.</exception>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_IndependentStream_ReconstructsNativeGray(bool temporalScan, CancellationToken cancellationToken)
    {
        const int Side = Av1DecoderFixtures.Dimension;
        const int LastTimestamp = 2;
        const int ExtendedPictureCount = 3;
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Av1, 0, 0, 0, Side, Side, default);
        await Assert.That(VideoDecoders.ReorderDepth(track)).IsEqualTo(0);
        using var decoder = VideoDecoders.Create(track) as Av1Decoder ?? throw new InvalidOperationException("The AV1 track did not open.");
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        var key = temporalScan ? Av1DecoderFixtures.IndependentMotionKey : Av1DecoderFixtures.IndependentKey;
        Av1DecoderFixtures.Load(packet, key, 0, key: true);
        decoder.Decode(packet, output, cancellationToken);
        var inter = temporalScan ? Av1DecoderFixtures.IndependentMotionScan : Av1DecoderFixtures.IndependentInter;
        Av1DecoderFixtures.Load(packet, inter, 1, key: false);
        decoder.Decode(packet, output, cancellationToken);
        if (!temporalScan)
        {
            Av1DecoderFixtures.Load(packet, Av1DecoderFixtures.IndependentPrimaryReference, LastTimestamp, key: false);
            decoder.Decode(packet, output, cancellationToken);
        }

        await Assert.That(output.Count).IsEqualTo(temporalScan ? LastTimestamp : ExtendedPictureCount);
        for (var index = 0; index < output.Count; index++)
        {
            await Assert.That(output[index].Time).IsEqualTo((double)index);
            await Assert.That(output[index].Y.AsSpan().ContainsAnyExcept(Neutral)).IsFalse();
            await Assert.That(output[index].U.AsSpan().ContainsAnyExcept(Neutral)).IsFalse();
            await Assert.That(output[index].V.AsSpan().ContainsAnyExcept(Neutral)).IsFalse();
        }
    }

    /// <summary>Checks the coded range is preserved in video while the same tile expands to full-range RGBA.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Decode_LimitedPalette_PreservesVideoLumaAndScalesAvif(CancellationToken cancellationToken)
    {
        const int Side = Av1DecoderFixtures.Dimension;
        var key = Av1DecoderFixtures.Key(show: true, separate: false, cancellationToken);
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, key, 0, key: true);
        decoder.Decode(packet, output, cancellationToken);
        await Assert.That(output[0].Y.AsSpan(0, Side).SequenceEqual(Av1DecoderFixtures.Stripe)).IsTrue();

        const int TileOffset = 5; // Two OBU prefix bytes and a 23-bit shown key header.
        var size = new ImageSize(Side, Side);
        var redGreenBlueAlpha = new byte[size.RedGreenBlueAlphaByteCount];
        var raster = new Av1RasterTarget(size, size, Side);
        var layout = new Av1TileDecode(size, raster, new(0, 0, false, true, false), FullRange: false);
        Av1StillBlock.Decode(key.AsSpan(TileOffset), layout, redGreenBlueAlpha, cancellationToken);
        ReadOnlySpan<byte> expected = [0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        await Assert.That(redGreenBlueAlpha.AsSpan(0, expected.Length).SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks inter prediction moves the reference samples and does not alias a recycled output frame.</summary>
    /// <param name="translate">Whether to use one-pixel movement instead of identity motion.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_InterPacket_UsesStoredSamples(bool translate, CancellationToken cancellationToken)
    {
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, Av1DecoderFixtures.Key(show: true, separate: false, cancellationToken), 0, key: true);
        decoder.Decode(packet, output, cancellationToken);
        var key = output[0];
        key.Y.AsSpan().Clear();
        decoder.Recycle(key);
        output.Clear();

        Av1DecoderFixtures.Load(packet, Av1DecoderFixtures.Inter(translate), 1, key: false);
        decoder.Decode(packet, output, cancellationToken);
        var predicted = output[0];
        await Assert.That(ReferenceEquals(predicted, key)).IsTrue();
        await Assert.That(MatchesStripe(predicted.Y, translate)).IsTrue();

        decoder.Reset();
        await Assert.That(() => decoder.Decode(packet, output, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>Decodes a hidden key from separate OBUs, then displays the reference at the later packet time.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Decode_ShowExisting_DisplaysHiddenKeyOnce(CancellationToken cancellationToken)
    {
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, Av1DecoderFixtures.Key(show: false, separate: true, cancellationToken), 0, key: true);
        decoder.Decode(packet, output, cancellationToken);
        await Assert.That(output.Count).IsEqualTo(0);

        Av1DecoderFixtures.Load(packet, Av1DecoderFixtures.ShowSlotZero, 1, key: false);
        decoder.Decode(packet, output, cancellationToken);
        await Assert.That(output.Count).IsEqualTo(1);
        await Assert.That(output[0].Time).IsEqualTo(1D);
        await Assert.That(MatchesStripe(output[0].Y, translate: false)).IsTrue();

        await Assert.That(() => decoder.Decode(packet, output, cancellationToken)).Throws<InvalidDataException>();
        decoder.Flush(output);
        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>Checks a cancelled packet does not publish a frame or fill reference slots.</summary>
    /// <param name="cancellationToken">Cancels generation of the fixture.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Decode_CancelledPacket_DoesNotPublishPicture(CancellationToken cancellationToken)
    {
        using var decoder = Create();
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, Av1DecoderFixtures.Key(show: true, separate: false, cancellationToken), 0, key: true);
        await Assert.That(() => decoder.Decode(packet, output, source.Token)).Throws<OperationCanceledException>();
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Checks the overload without a token decodes a frame.</summary>
    /// <param name="cancellationToken">Cancels generation of the fixture.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Decode_WithoutToken_DecodesTheKeyFrame(CancellationToken cancellationToken)
    {
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, Av1DecoderFixtures.Key(show: true, separate: false, cancellationToken), 0, key: true);
        VideoDecoder generic = decoder;
        generic.Decode(packet, output);
        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>Checks a track of another codec does not open.</summary>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Create_OtherCodec_ReturnsNull()
    {
        const int Side = Av1DecoderFixtures.Dimension;
        var other = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.H264, 0, 0, 0, Side, Side, default);
        await Assert.That(Av1Decoder.Create(other)).IsNull();
    }

    /// <summary>Checks that control units with a bad body or no support are refused.</summary>
    /// <param name="hex">The temporal unit bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("120100")]
    [Arguments("220100")]
    public async Task Decode_DamagedControlUnits_ThrowInvalidData(string hex, CancellationToken cancellationToken)
    {
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, Convert.FromHexString(hex), 0, key: false);
        await Assert.That(() => decoder.Decode(packet, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that tile lists and redundant frame headers are refused.</summary>
    /// <param name="hex">The temporal unit bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("4200")]
    [Arguments("3A00")]
    public async Task Decode_TileListOrRedundantHeader_ThrowsNotSupported(string hex, CancellationToken cancellationToken)
    {
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, Convert.FromHexString(hex), 0, key: false);
        await Assert.That(() => decoder.Decode(packet, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Checks that a separate frame header that is not followed by its tile group is refused, at the end of the unit and before another unit.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Decode_FrameHeaderWithoutItsTileGroup_IsRefused(CancellationToken cancellationToken)
    {
        const int HeaderBytes = 2;
        var key = Av1DecoderFixtures.Key(show: true, separate: true, cancellationToken);
        var headerOnly = key[..(HeaderBytes + key[1])];
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, headerOnly, 0, key: true);
        await Assert.That(() => decoder.Decode(packet, output, cancellationToken)).Throws<InvalidDataException>();
        Av1DecoderFixtures.Load(packet, [.. headerOnly, .. headerOnly], 0, key: true);
        await Assert.That(() => decoder.Decode(packet, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a temporal delimiter without a payload decodes nothing and is not an error.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Decode_EmptyTemporalDelimiter_DecodesNothing(CancellationToken cancellationToken)
    {
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, Convert.FromHexString("1200"), 0, key: false);
        decoder.Decode(packet, output, cancellationToken);
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Checks that units of a reserved type are skipped.</summary>
    /// <param name="hex">The temporal unit bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments("0200")]
    [Arguments("4A00")]
    [Arguments("7200")]
    public async Task Decode_ReservedUnitTypes_AreSkipped(string hex, CancellationToken cancellationToken)
    {
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, Convert.FromHexString(hex), 0, key: false);
        decoder.Decode(packet, output, cancellationToken);
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Checks that metadata and padding units are skipped.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Decode_MetadataAndPadding_AreSkipped(CancellationToken cancellationToken)
    {
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, Convert.FromHexString("2A007A00"), 0, key: false);
        decoder.Decode(packet, output, cancellationToken);
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Checks that a frame needs a sequence header from the track or the stream.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The test track did not open.</exception>
    [Test]
    public async Task Decode_FrameWithoutSequence_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int Side = Av1DecoderFixtures.Dimension;
        using var decoder = Av1Decoder.Create(new(0, MediaTrackKind.Video, MediaCodec.Av1, 0, 0, 0, Side, Side, default))
            ?? throw new InvalidOperationException("The AV1 track did not open.");
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, Av1DecoderFixtures.IndependentInter, 0, key: false);
        await Assert.That(() => decoder.Decode(packet, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a repeated sequence header keeps the stored pictures and a different one replaces them.</summary>
    /// <param name="repeat">Whether the stream repeats the sequence of the track.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Decode_SequenceHeader_RepeatedOrReplaced(bool repeat, CancellationToken cancellationToken)
    {
        const int ConfigurationPrefix = 4;
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        var key = Av1DecoderFixtures.Key(show: true, separate: false, cancellationToken);
        byte[] bytes = repeat ? [.. Av1DecoderFixtures.Track().Configuration.Span[ConfigurationPrefix..], .. key] : [.. Av1DecoderFixtures.IndependentKey];
        Av1DecoderFixtures.Load(packet, bytes, 0, key: true);
        decoder.Decode(packet, output, cancellationToken);
        await Assert.That(output.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a tile that cannot be decoded gives its frame back and publishes nothing.</summary>
    /// <param name="cancellationToken">Cancels generation of the fixtures.</param>
    /// <returns>The asynchronous test.</returns>
    [Test]
    public async Task Decode_DamagedInterTile_ThrowsInvalidDataAndPublishesNothing(CancellationToken cancellationToken)
    {
        using var decoder = Create();
        var packet = new MediaPacket();
        List<VideoFrame> output = [];
        Av1DecoderFixtures.Load(packet, Av1DecoderFixtures.Key(show: true, separate: false, cancellationToken), 0, key: true);
        decoder.Decode(packet, output, cancellationToken);
        output.Clear();

        var inter = Av1DecoderFixtures.Inter(translate: false);
        inter[^1] = 0xFF;
        Av1DecoderFixtures.Load(packet, inter, 1, key: false);
        await Assert.That(() => decoder.Decode(packet, output, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(output.Count).IsEqualTo(0);
    }

    /// <summary>Opens the configured monochrome test decoder.</summary>
    /// <returns>The managed AV1 decoder.</returns>
    /// <exception cref="InvalidOperationException">The generated track could not be opened.</exception>
    private static Av1Decoder Create() => Av1Decoder.Create(Av1DecoderFixtures.Track()) ?? throw new InvalidOperationException("The generated AV1 track did not open.");

    /// <summary>Checks a candidate native plane against the original or edge-extended translated raster.</summary>
    /// <param name="luma">The decoded plane.</param>
    /// <param name="translate">Whether the reference is shifted by one column.</param>
    /// <returns>Whether every sample matches the displacement.</returns>
    private static bool MatchesStripe(ReadOnlySpan<byte> luma, bool translate)
    {
        const int Side = Av1DecoderFixtures.Dimension;
        var stripe = Av1DecoderFixtures.Stripe;
        for (var index = 0; index < luma.Length; index++)
        {
            var column = Math.Min((index % Side) + (translate ? 1 : 0), Side - 1);
            if (luma[index] != stripe[column])
            {
                return false;
            }
        }

        return luma.Length == Av1DecoderFixtures.Area;
    }
}
