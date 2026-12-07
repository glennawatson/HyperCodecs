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
        var rgba = new byte[size.RgbaByteCount];
        var raster = new Av1RasterTarget(size, size, Side);
        var layout = new Av1TileDecode(size, raster, new(0, 0, false, true, false), FullRange: false);
        Av1StillBlock.Decode(key.AsSpan(TileOffset), layout, rgba, cancellationToken);
        ReadOnlySpan<byte> expected = [0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        await Assert.That(rgba.AsSpan(0, expected.Length).SequenceEqual(expected)).IsTrue();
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
