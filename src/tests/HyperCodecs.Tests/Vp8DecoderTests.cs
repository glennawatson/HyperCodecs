// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images.Webp;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks VP8 picture reconstruction and lifetime across packet boundaries.</summary>
public sealed class Vp8DecoderTests
{
    /// <summary>A size with partial macroblocks and an odd chroma width.</summary>
    private const int Width = 33;

    /// <summary>A size with partial macroblocks and an odd chroma height.</summary>
    private const int Height = 19;

    /// <summary>The square plane used to compare whole-block and subblock interpolation.</summary>
    private const int MotionPlaneEdge = 32;

    /// <summary>The sample count of the randomized interpolation reference plane.</summary>
    private const int MotionPlaneLength = MotionPlaneEdge * MotionPlaneEdge;

    /// <summary>Checks that every picture of a libvpx clip matches FFmpeg's output sample for sample.</summary>
    /// <param name="name">The name of the clip and of its list of frame hashes, without the extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("vp8-slices")]
    [Arguments("vp8-simple-filter")]
    [Arguments("vp8-bilinear-full-pel")]
    [Arguments("vp8-cyclic-refresh")]
    [Arguments("vp8-altref")]
    [Arguments("vp8-sharp-static")]
    [Arguments("vp8-eight-partitions")]
    [Arguments("vp8-low-sharpness")]
    [Arguments("vp8-altref-zoom")]
    public Task Decode_LibvpxClip_MatchesTheReferenceSampleForSample(string name) => VideoFixtures.AssertPicturesMatchAsync(name, ".webm");

    /// <summary>Checks which tracks get a decoder and the reorder depth that goes with it.</summary>
    /// <param name="kind">The track kind.</param>
    /// <param name="codec">The track codec.</param>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    /// <param name="supported">Whether the track is a usable VP8 picture track.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MediaTrackKind.Video, MediaCodec.Vp8, Width, Height, true)]
    [Arguments(MediaTrackKind.Audio, MediaCodec.Vp8, Width, Height, false)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Vp9, Width, Height, false)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Vp8, 0, Height, false)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Vp8, Width, 0, false)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Vp8, Vp8VideoTag.MaximumDimension + 1, Height, false)]
    [Arguments(MediaTrackKind.Video, MediaCodec.Vp8, Width, Vp8VideoTag.MaximumDimension + 1, false)]
    public async Task Create_TrackMetadata_DecidesSupport(MediaTrackKind kind, MediaCodec codec, int width, int height, bool supported)
    {
        MediaTrack track = new(0, kind, codec, 0, 0, 0, width, height, default);
        using var decoder = Vp8Decoder.Create(track);
        await Assert.That(decoder is not null).IsEqualTo(supported);
        await Assert.That(Vp8Decoder.ReorderDepth(track)).IsEqualTo(supported ? 0 : -1);
        await Assert.That(static () => Vp8Decoder.Create(TestArguments.Null<MediaTrack>())).Throws<ArgumentNullException>();
    }

    /// <summary>Checks that flushing adds nothing, that a null list is refused and that disposing twice leaves a decoder that refuses packets.</summary>
    /// <param name="cancellationToken">Cancels key frame encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Flush_ThenDisposeTwice_LeavesADecoderThatRefusesPackets(CancellationToken cancellationToken)
    {
        var decoder = Vp8Decoder.Create(Vp8DecoderFixtures.Track(Width, Height));
        ArgumentNullException.ThrowIfNull(decoder);
        var frames = new List<VideoFrame>();
        decoder.Flush(frames);
        await Assert.That(frames.Count).IsEqualTo(0);
        await Assert.That(() => decoder.Flush(TestArguments.Null<List<VideoFrame>>())).Throws<ArgumentNullException>();
        decoder.Dispose();
        decoder.Dispose();
        await Assert.That(() => decoder.Decode(Vp8DecoderFixtures.Key(Width, Height, cancellationToken), frames, cancellationToken)).Throws<ObjectDisposedException>();
    }

    /// <summary>Checks that a keyframe that declares the reserved color space is refused and leaves the decoder ready for the next keyframe.</summary>
    /// <param name="cancellationToken">Cancels key frame encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ReservedColorSpace_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        const int ControlPartitionStart = 10;
        const byte FirstBoolean = 0x80;
        var good = Vp8DecoderFixtures.Key(Width, Height, cancellationToken);
        var damaged = good.Data.ToArray();
        damaged[ControlPartitionStart] |= FirstBoolean;
        var packet = new MediaPacket();
        damaged.CopyTo(packet.Begin(0, damaged.Length, 0, 0, true));
        using var decoder = Vp8Decoder.Create(Vp8DecoderFixtures.Track(Width, Height));
        ArgumentNullException.ThrowIfNull(decoder);
        var frames = new List<VideoFrame>();
        await Assert.That(() => decoder.Decode(packet, frames, cancellationToken)).Throws<InvalidDataException>();
        decoder.Decode(good, frames, cancellationToken);
        await Assert.That(frames.Count).IsEqualTo(1);
    }

    /// <summary>Checks that a hidden keyframe supplies a reference without displaying a picture.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task Decode_HiddenKeyframe_OnlyDisplaysFollowingPrediction(CancellationToken cancellationToken)
    {
        const int PacketLength = 2170;
        const byte HiddenKeyframeTag = 0xC6;
        var source = Vp8DecoderFixtures.Key(Width, Height, cancellationToken);
        var packet = new MediaPacket();
        var bytes = packet.Begin(0, PacketLength, 0, 0, true);
        source.Data[..PacketLength].CopyTo(bytes);
        bytes[0] = HiddenKeyframeTag;
        var track = Vp8DecoderFixtures.Track(Width, Height);
        using var decoder = Vp8Decoder.Create(track);
        ArgumentNullException.ThrowIfNull(decoder);
        List<VideoFrame> frames = [];
        decoder.Decode(packet, frames, cancellationToken);
        await Assert.That(frames.Count).IsEqualTo(0);

        decoder.Decode(Vp8DecoderFixtures.Repeat(track, 1, show: true), frames, cancellationToken);
        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(frames[0].Time).IsEqualTo(1D);
    }

    /// <summary>Predicts shown and hidden frames from a previously decoded keyframe.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task Repeat_WithHiddenReference_PreservesPlanesAndDisplayOrder(CancellationToken cancellationToken)
    {
        const double Time = 0.125;
        var track = Vp8DecoderFixtures.Track(Width, Height);
        using var decoder = VideoDecoders.Create(track);
        ArgumentNullException.ThrowIfNull(decoder);
        var frames = new List<VideoFrame>();
        decoder.Decode(Vp8DecoderFixtures.Key(Width, Height, cancellationToken), frames);
        await Assert.That(frames.Count).IsEqualTo(1);
        var key = frames[0];
        decoder.Decode(Vp8DecoderFixtures.Repeat(track, Time, show: false), frames);
        await Assert.That(frames.Count).IsEqualTo(1);

        decoder.Decode(Vp8DecoderFixtures.Repeat(track, Time + Time, show: true), frames);
        decoder.Flush(frames);
        await Assert.That(frames.Count).IsEqualTo(1 + 1);
        var predicted = frames[^1];
        await Assert.That(predicted.Time).IsEqualTo(Time + Time);
        await Assert.That(predicted.Width).IsEqualTo(Width);
        await Assert.That(predicted.Height).IsEqualTo(Height);
        await Assert.That(predicted.Y.AsSpan().SequenceEqual(key.Y)).IsTrue();
        await Assert.That(predicted.U.AsSpan().SequenceEqual(key.U)).IsTrue();
        await Assert.That(predicted.V.AsSpan().SequenceEqual(key.V)).IsTrue();
    }

    /// <summary>Verifies reset drops prediction state and the caller can recycle output storage after a seek.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task Reset_RejectsInterframeAndAllowsKeyframeRecovery(CancellationToken cancellationToken)
    {
        var track = Vp8DecoderFixtures.Track(Width, Height);
        using var decoder = Vp8Decoder.Create(track);
        ArgumentNullException.ThrowIfNull(decoder);
        var frames = new List<VideoFrame>();
        var key = Vp8DecoderFixtures.Key(Width, Height, cancellationToken);
        var predicted = Vp8DecoderFixtures.Repeat(track, 1, show: true);
        decoder.Decode(key, frames, cancellationToken);
        var first = frames[0];
        decoder.Recycle(first);
        frames.Clear();
        decoder.Reset();

        await Assert.That(() => decoder.Decode(predicted, frames, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(frames.Count).IsEqualTo(0);
        decoder.Decode(key, frames, cancellationToken);
        await Assert.That(frames.Count).IsEqualTo(1);
        await Assert.That(ReferenceEquals(frames[0], first)).IsTrue();
    }

    /// <summary>Verifies an already-cancelled decode does not consume or invalidate a reference.</summary>
    /// <param name="cancellationToken">Cancels setup and the recovery decode.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task CancelledPacket_KeepsReference(CancellationToken cancellationToken)
    {
        var track = Vp8DecoderFixtures.Track(Width, Height);
        using var decoder = Vp8Decoder.Create(track);
        ArgumentNullException.ThrowIfNull(decoder);
        var frames = new List<VideoFrame>();
        decoder.Decode(Vp8DecoderFixtures.Key(Width, Height, cancellationToken), frames, cancellationToken);
        var predicted = Vp8DecoderFixtures.Repeat(track, 1, show: true);
        var cancelled = new CancellationToken(canceled: true);
        await Assert.That(() => decoder.Decode(predicted, frames, cancelled)).Throws<OperationCanceledException>();
        await Assert.That(frames.Count).IsEqualTo(1);
        decoder.Decode(predicted, frames, cancellationToken);
        await Assert.That(frames.Count).IsEqualTo(1 + 1);
    }

    /// <summary>Checks the NEWMV differential and subsequent NEAREST modes against their expected golden-frame sampling.</summary>
    /// <param name="cancellationToken">Cancels setup and reconstruction.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    public async Task FractionalInterframe_UsesGoldenReferenceAndNearestVector(CancellationToken cancellationToken)
    {
        const int Edge = Vp8Decode.MacroblockEdge << 1;
        const int HalfPixel = Vp8MotionVector.FractionScale >> 1;
        const int QuarterPixel = HalfPixel >> 1;
        var track = Vp8DecoderFixtures.Track(Edge, Edge);
        using var decoder = Vp8Decoder.Create(track);
        ArgumentNullException.ThrowIfNull(decoder);
        var frames = new List<VideoFrame>();
        decoder.Decode(Vp8DecoderFixtures.Key(Edge, Edge, cancellationToken), frames, cancellationToken);
        decoder.Decode(Vp8DecoderFixtures.Fractional(track), frames, cancellationToken);
        await Assert.That(frames.Count).IsEqualTo(1 + 1);
        var key = frames[0];
        var predicted = frames[^1];
        await Assert.That(MatchesMotion(key.Y, predicted.Y, Edge, HalfPixel)).IsTrue();
        await Assert.That(MatchesMotion(key.U, predicted.U, key.ChromaWidth, QuarterPixel)).IsTrue();
        await Assert.That(MatchesMotion(key.V, predicted.V, key.ChromaWidth, QuarterPixel)).IsTrue();
    }

    /// <summary>Decodes a short coefficient partition when every macroblock skips reading tokens.</summary>
    /// <param name="omitPadding">Whether the writer omits the optional final byte of an unused token partition.</param>
    /// <param name="cancellationToken">Cancels setup and reconstruction.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ShortCoefficientPartition_NoTokens_ReconstructsReference(bool omitPadding, CancellationToken cancellationToken)
    {
        var track = Vp8DecoderFixtures.Track(Width, Height);
        using var decoder = Vp8Decoder.Create(track);
        ArgumentNullException.ThrowIfNull(decoder);
        var frames = new List<VideoFrame>();
        decoder.Decode(Vp8DecoderFixtures.Key(Width, Height, cancellationToken), frames, cancellationToken);
        var repeat = Vp8DecoderFixtures.Repeat(track, 1, show: true);
        var length = repeat.Length - (omitPadding ? 1 : 0);
        var packet = new MediaPacket();
        repeat.Data[..length].CopyTo(packet.Begin(0, length, repeat.Time, 0, false));
        decoder.Decode(packet, frames, cancellationToken);
        await Assert.That(frames.Count).IsEqualTo(1 + 1);
        await Assert.That(frames[^1].Y.AsSpan().SequenceEqual(frames[0].Y)).IsTrue();
    }

    /// <summary>Checks that a half-sample motion vector shifts a linear ramp by exactly half a step on each axis.</summary>
    /// <param name="bicubic">Whether the frame version selects the six-tap interpolation kernel.</param>
    /// <returns>A task that completes after verification.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FractionalPrediction_InterpolatesLinearRamp(bool bicubic)
    {
        const int Stride = 24;
        const int Rows = 16;
        const int BlockEdge = 8;
        const int BlockStart = 4;
        const int HalfPixel = Vp8MotionVector.FractionScale >> 1;
        const int ColumnStep = 6;
        const int RowStep = 4;
        const int ExpectedShift = (ColumnStep + RowStep) >> 1;
        var source = new byte[Stride * Rows];
        var result = new byte[source.Length];
        for (var row = 0; row < Rows; row++)
        {
            for (var column = 0; column < Stride; column++)
            {
                source[(row * Stride) + column] = (byte)((column * ColumnStep) + (row * RowStep));
            }
        }

        Vp8Interpolate.Predict(source, result, new(BlockStart, BlockStart, BlockEdge, Stride), new(HalfPixel, HalfPixel), bicubic);
        for (var position = BlockStart; position < BlockStart + BlockEdge; position++)
        {
            var index = (position * Stride) + BlockStart;
            await Assert.That(result[index]).IsEqualTo((byte)(source[index] + ExpectedShift));
            await Assert.That(result[index + BlockEdge - 1]).IsEqualTo((byte)(source[index + BlockEdge - 1] + ExpectedShift));
        }
    }

    /// <summary>Checks interior SIMD and edge handling against equivalent 4×4 scalar predictions.</summary>
    /// <param name="cancellationToken">Cancels randomized sample checking.</param>
    [Test]
    public void WholeBlockAndScalarSubblocks_PredictIdenticalSamples(CancellationToken cancellationToken)
    {
        const int Cases = 80;
        const int Offset = Vp8Decode.MacroblockEdge >> 1;
        const int Range = Vp8MotionVector.FractionScale * Offset;
        Gen.Select(
                Gen.Int[-Range, Range],
                Gen.Int[-Range, Range],
                Gen.Bool,
                Gen.Byte.Array[MotionPlaneLength],
                static (x, y, bicubic, plane) => new MotionSample(new(x, y), bicubic, plane))
            .Sample(sample => MatchesSubblocks(sample, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Fuzzes truncation and byte mutation of both frame types and checks packet output bounds.</summary>
    /// <param name="cancellationToken">Cancels sampling and reconstruction.</param>
    [Test]
    public void MutatedPackets_RejectOrEmitOneBoundedFrame(CancellationToken cancellationToken)
    {
        const int Iterations = 160;
        var track = Vp8DecoderFixtures.Track(Width, Height);
        var key = Vp8DecoderFixtures.Key(Width, Height, cancellationToken);
        var predicted = Vp8DecoderFixtures.Repeat(track, 1, show: true);
        Gen.Bool.SelectMany(isKey =>
        {
            var seed = isKey ? key : predicted;
            return Gen.Select(
                Gen.Int[0, seed.Length - 1],
                Gen.Byte[1, byte.MaxValue],
                Gen.Int[0, seed.Length],
                (offset, mask, length) => new Vp8Mutation(seed, offset, mask, length));
        }).Sample(mutation => CheckMutation(track, key, mutation, cancellationToken), iter: Iterations, threads: 1);
    }

    /// <summary>Decodes one generated packet using a valid starting reference.</summary>
    /// <param name="track">The dimensions to support.</param>
    /// <param name="key">An unmodified keyframe.</param>
    /// <param name="mutation">The mutation and resulting packet size.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether the decoder either rejected the packet or emitted a picture of the expected size.</returns>
    private static bool CheckMutation(MediaTrack track, MediaPacket key, Vp8Mutation mutation, CancellationToken cancellationToken)
    {
        using var decoder = Vp8Decoder.Create(track);
        ArgumentNullException.ThrowIfNull(decoder);
        var frames = new List<VideoFrame>();
        decoder.Decode(key, frames, cancellationToken);
        decoder.Recycle(frames[0]);
        frames.Clear();
        var packet = new MediaPacket();
        var bytes = packet.Begin(0, mutation.Length, 1, 0, mutation.Seed.IsKey);
        mutation.Seed.Data[..mutation.Length].CopyTo(bytes);
        if (mutation.Offset < mutation.Length)
        {
            bytes[mutation.Offset] ^= mutation.Mask;
        }

        try
        {
            decoder.Decode(packet, frames, cancellationToken);
            return frames.Count == 0 || (frames.Count == 1 && HasExpectedLayout(frames[0], track));
        }
        catch (InvalidDataException)
        {
            return frames.Count == 0;
        }
    }

    /// <summary>Checks the dimensions and cropped plane lengths of a reconstructed picture.</summary>
    /// <param name="frame">The decoder's output.</param>
    /// <param name="track">The coded geometry.</param>
    /// <returns>Whether the dimensions and all three plane lengths agree.</returns>
    private static bool HasExpectedLayout(VideoFrame frame, MediaTrack track)
    {
        var chromaLength = (((track.Width - 1) >> 1) + 1) * (((track.Height - 1) >> 1) + 1);
        return frame.Width == track.Width && frame.Height == track.Height
            && frame.Y.Length == track.Width * track.Height && frame.U.Length == chromaLength && frame.V.Length == chromaLength;
    }

    /// <summary>Compares a predicted plane with the same motion applied directly in scalar subblocks.</summary>
    /// <param name="source">The plane from the golden picture.</param>
    /// <param name="predicted">The plane predicted by the interframe.</param>
    /// <param name="stride">The width of each plane row.</param>
    /// <param name="vector">The equal horizontal and vertical offsets in eighth-sample units.</param>
    /// <returns>Whether every predicted sample matches the expected motion.</returns>
    private static bool MatchesMotion(ReadOnlySpan<byte> source, ReadOnlySpan<byte> predicted, int stride, int vector)
    {
        const int Block = Vp8Coefficients.Edge;
        Span<byte> storage = stackalloc byte[MotionPlaneLength];
        var expected = storage[..source.Length];
        for (var row = 0; row < stride; row += Block)
        {
            for (var column = 0; column < stride; column += Block)
            {
                Vp8Interpolate.Predict(source, expected, new(column, row, Block, stride), new(vector, vector), bicubic: true);
            }
        }

        return expected.SequenceEqual(predicted);
    }

    /// <summary>Predicts the same rectangle using each supported sample-block width.</summary>
    /// <param name="sample">The source plane and generated motion vector.</param>
    /// <param name="cancellationToken">Cancels randomized sample checking.</param>
    /// <returns>Whether all output samples match the four-sample scalar path.</returns>
    private static bool MatchesSubblocks(MotionSample sample, CancellationToken cancellationToken)
    {
        const int WholeBlock = Vp8Decode.MacroblockEdge;
        const int ChromaBlock = WholeBlock >> 1;
        const int Subblock = Vp8Coefficients.Edge;
        cancellationToken.ThrowIfCancellationRequested();
        Span<byte> scalar = stackalloc byte[MotionPlaneLength];
        Span<byte> whole = stackalloc byte[MotionPlaneLength];
        Span<byte> chroma = stackalloc byte[MotionPlaneLength];
        scalar.Clear();
        whole.Clear();
        chroma.Clear();
        Vp8Interpolate.Predict(sample.Plane, whole, new(0, 0, WholeBlock, MotionPlaneEdge), sample.Vector, sample.Bicubic);
        for (var y = 0; y < WholeBlock; y += Subblock)
        {
            for (var x = 0; x < WholeBlock; x += Subblock)
            {
                Vp8Interpolate.Predict(sample.Plane, scalar, new(x, y, Subblock, MotionPlaneEdge), sample.Vector, sample.Bicubic);
            }
        }

        for (var y = 0; y < WholeBlock; y += ChromaBlock)
        {
            for (var x = 0; x < WholeBlock; x += ChromaBlock)
            {
                Vp8Interpolate.Predict(sample.Plane, chroma, new(x, y, ChromaBlock, MotionPlaneEdge), sample.Vector, sample.Bicubic);
            }
        }

        return scalar.SequenceEqual(whole) && scalar.SequenceEqual(chroma);
    }

    /// <summary>A changed byte inside a possibly truncated packet.</summary>
    /// <param name="Seed">The original packet.</param>
    /// <param name="Offset">The byte position to change.</param>
    /// <param name="Mask">The flipped bits.</param>
    /// <param name="Length">The retained prefix length.</param>
    private readonly record struct Vp8Mutation(MediaPacket Seed, int Offset, byte Mask, int Length);

    /// <summary>A randomized plane and fractional prediction operation.</summary>
    /// <param name="Vector">The motion offsets in eighth-pixel units.</param>
    /// <param name="Bicubic">Whether to apply the six-tap filter.</param>
    /// <param name="Plane">The reference samples.</param>
    private readonly record struct MotionSample(Vp8MotionVector Vector, bool Bicubic, byte[] Plane);
}
