// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks generated APNG framing, sequence numbers, pixels and timing against PNG Third Edition §11.3.6.</summary>
public sealed class PngAnimationEncoderTests
{
    /// <summary>The number of frames in the test animation.</summary>
    private const int FrameCount = 2;

    /// <summary>The number of pixels in a row of the exact-value test image.</summary>
    private const int SmallWidth = 2;

    /// <summary>The width and height limit of generated frames.</summary>
    private const int MaximumGeneratedEdge = 17;

    /// <summary>The number of generated frame pairs to check.</summary>
    private const int FuzzIterations = 96;

    /// <summary>The time budget of the generated cases, in milliseconds.</summary>
    private const int FuzzTimeoutMilliseconds = 30_000;

    /// <summary>Gets the dimensions used to check exact chunk payloads.</summary>
    private static ImageSize SmallSize => new(SmallWidth, 1);

    /// <summary>Checks APNG controls, nonzero and infinite play counts, and byte-for-byte pixels.</summary>
    /// <param name="loopCount">The number of plays.</param>
    /// <param name="interlaced">Whether the encoded default image and frame data use Adam7.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, false)]
    [Arguments(7, false)]
    [Arguments(0, true)]
    [Arguments(7, true)]
    public async Task Encode_TwoFrames_WritesControlsAndPreservesPixels(int loopCount, bool interlaced, CancellationToken cancellationToken)
    {
        const int QuarterSecond = 250;
        const int EighthSecond = 125;
        const uint FirstDataSequence = 2;
        var frames = new ImageAnimationFrame[]
        {
            new(Convert.FromHexString("FF0000FF12345600"), TimeSpan.FromMilliseconds(QuarterSecond)),
            new(Convert.FromHexString("112233004080C080"), TimeSpan.FromMilliseconds(EighthSecond)),
        };
        var destination = new ArrayBufferWriter<byte>();
        PngAnimationEncoder.Encode(frames, SmallSize, loopCount, interlaced, destination, cancellationToken);
        var image = destination.WrittenMemory;
        var position = PngImage.SignatureLength;
        var header = ReadExpectedChunk(image.Span, ref position, PngChunk.Header, cancellationToken);
        var declaration = ReadExpectedChunk(image.Span, ref position, PngAnimationReader.AnimationControl, cancellationToken);
        var first = ReadExpectedChunk(image.Span, ref position, PngAnimationReader.FrameControl, cancellationToken);
        _ = ReadExpectedChunk(image.Span, ref position, PngChunk.ImageData, cancellationToken);
        var second = ReadExpectedChunk(image.Span, ref position, PngAnimationReader.FrameControl, cancellationToken);
        var payload = ReadExpectedChunk(image.Span, ref position, PngAnimationReader.FrameData, cancellationToken);
        var trailer = ReadExpectedChunk(image.Span, ref position, PngChunk.End, cancellationToken);

        await Assert.That(header.Data(image.Span)[^1]).IsEqualTo(interlaced ? (byte)1 : (byte)0);
        await Assert.That(Convert.ToHexString(declaration.Data(image.Span))).IsEqualTo(loopCount == 0 ? "0000000200000000" : "0000000200000007");
        await Assert.That(Convert.ToHexString(first.Data(image.Span))).IsEqualTo("0000000000000002000000010000000000000000000100040000");
        await Assert.That(Convert.ToHexString(second.Data(image.Span))).IsEqualTo("0000000100000002000000010000000000000000000100080000");
        await Assert.That(BinaryPrimitives.ReadUInt32BigEndian(payload.Data(image.Span))).IsEqualTo(FirstDataSequence);
        await Assert.That(trailer.Length).IsEqualTo(0);
        await Assert.That(position).IsEqualTo(image.Length);
        await Assert.That(RoundTrips(frames, SmallSize, image, cancellationToken)).IsTrue();
        var fallback = new byte[SmallSize.RedGreenBlueAlphaByteCount];
        await Assert.That(PngImage.Decode(image, fallback, cancellationToken)).IsEqualTo(SmallSize);
        await Assert.That(fallback.AsSpan().SequenceEqual(frames[0].Pixels.Span)).IsTrue();
    }

    /// <summary>Checks that every fdAT in a split frame receives a distinct sequence number.</summary>
    /// <param name="interlaced">Whether the shared header and every frame use Adam7.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_FragmentedFrames_IncrementsSequenceAcrossChunkBoundaries(bool interlaced, CancellationToken cancellationToken)
    {
        const int Edge = 129;
        const int Seed = 12_379;
        var size = new ImageSize(Edge, Edge);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        new SeededRandom(Seed).NextBytes(pixels);
        ImageAnimationFrame[] frames = [new(pixels, TimeSpan.Zero), new(pixels, TimeSpan.Zero), new(pixels, TimeSpan.Zero)];
        var destination = new ArrayBufferWriter<byte>();
        PngAnimationEncoder.Encode(frames, size, 0, interlaced, destination, cancellationToken);
        var image = destination.WrittenMemory;
        var fragmentedChunks = CountSequencedPayloads(image.Span, cancellationToken);
        await Assert.That(fragmentedChunks).IsGreaterThan(FrameCount);
        await Assert.That(RoundTrips(frames, size, image, cancellationToken)).IsTrue();
    }

    /// <summary>Checks that positive delays shorter than a representable interval do not become immediate frames.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_SubMinimumPositiveDelay_WritesShortestPositiveFraction(CancellationToken cancellationToken)
    {
        const int MinimumDecodedDelayTicks = 153;
        var size = new ImageSize(1, 1);
        ImageAnimationFrame[] frames = [new(new byte[ImageSize.PixelBytes], TimeSpan.FromTicks(1))];
        var image = Encode(frames, size, 0, cancellationToken);
        var delay = PngAnimation.GetFrameDelay(image.Span, 0, cancellationToken);
        await Assert.That(delay).IsEqualTo(TimeSpan.FromTicks(MinimumDecodedDelayTicks));
    }

    /// <summary>Checks that an invalid delay in a later frame is detected before writing the signature.</summary>
    /// <param name="ticks">The invalid delay in ticks.</param>
    /// <param name="cancellationToken">Cancels validation.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-1L)]
    [Arguments(PngFrameDelay.MaximumTicks + 1)]
    public async Task Encode_InvalidDelayInLaterFrame_LeavesWriterUntouched(long ticks, CancellationToken cancellationToken)
    {
        var pixels = new byte[SmallSize.RedGreenBlueAlphaByteCount];
        ImageAnimationFrame[] frames = [new(pixels, TimeSpan.Zero), new(pixels, TimeSpan.FromTicks(ticks))];
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => PngAnimationEncoder.Encode(frames, SmallSize, 0, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks lossless pixels and exact millisecond delays across generated narrow and wide RGBA8 frames.</summary>
    /// <param name="interlaced">Whether to encode every frame with Adam7.</param>
    /// <param name="cancellationToken">Cancels generation or round trips.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [Timeout(FuzzTimeoutMilliseconds)]
    public async Task Encode_GeneratedFrames_RoundTripsComposition(bool interlaced, CancellationToken cancellationToken)
    {
        const string Seed = "0N0XIzNsQ0O2";
        const int MaximumDelay = 4_000;
        var size = Gen.Select(Gen.Int[1, MaximumGeneratedEdge], Gen.Int[1, MaximumGeneratedEdge], static (x, y) => new ImageSize(x, y));
        var samples = size.SelectMany(static dimensions => Gen.Select(
            Gen.Byte.Array[dimensions.RedGreenBlueAlphaByteCount * FrameCount],
            Gen.Int[0, MaximumDelay],
            Gen.Int[0, MaximumDelay],
            (pixels, first, second) => new Sample(dimensions, pixels, first, second)));
        var verified = 0;
        samples.Sample(
            sample =>
            {
                var length = sample.Size.RedGreenBlueAlphaByteCount;
                ImageAnimationFrame[] frames =
                [
                    new(sample.Pixels.AsMemory(0, length), TimeSpan.FromMilliseconds(sample.FirstDelay)),
                    new(sample.Pixels.AsMemory(length), TimeSpan.FromMilliseconds(sample.SecondDelay)),
                ];
                var destination = new ArrayBufferWriter<byte>();
                PngAnimationEncoder.Encode(frames, sample.Size, 0, interlaced, destination, cancellationToken);
                verified++;
                return RoundTrips(frames, sample.Size, destination.WrittenMemory, cancellationToken);
            },
            iter: FuzzIterations,
            seed: Seed,
            threads: 1);
        await Assert.That(verified).IsGreaterThanOrEqualTo(FuzzIterations);
    }

    /// <summary>Encodes generated frames into a fresh output buffer.</summary>
    /// <param name="frames">The original frame sequence.</param>
    /// <param name="size">The shared canvas dimensions.</param>
    /// <param name="loopCount">The number of plays.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>The complete APNG datastream.</returns>
    private static ReadOnlyMemory<byte> Encode(ReadOnlySpan<ImageAnimationFrame> frames, ImageSize size, int loopCount, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        PngAnimationEncoder.Encode(frames, size, loopCount, output, cancellationToken);
        return output.WrittenMemory;
    }

    /// <summary>Checks timing and pixels on each composited canvas.</summary>
    /// <param name="expected">The original frames.</param>
    /// <param name="size">The expected canvas size.</param>
    /// <param name="encoded">The complete encoded datastream.</param>
    /// <param name="cancellationToken">Cancels frame decoding.</param>
    /// <returns>Whether the decoded sequence matches the input.</returns>
    private static bool RoundTrips(ReadOnlySpan<ImageAnimationFrame> expected, ImageSize size, ReadOnlyMemory<byte> encoded, CancellationToken cancellationToken)
    {
        if (PngAnimation.GetFrameCount(encoded.Span, cancellationToken) != expected.Length)
        {
            return false;
        }

        var output = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < expected.Length; index++)
        {
            if (PngAnimation.DecodeFrame(encoded, index, output, cancellationToken) != size
                || !output.AsSpan().SequenceEqual(expected[index].Pixels.Span)
                || PngAnimation.GetFrameDelay(encoded.Span, index, cancellationToken) != expected[index].Delay)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Reads the expected chunk type and checks its CRC.</summary>
    /// <param name="source">The encoded PNG.</param>
    /// <param name="position">The next chunk boundary.</param>
    /// <param name="type">The expected chunk type.</param>
    /// <param name="cancellationToken">Cancels chunk validation.</param>
    /// <returns>The chunk's source range.</returns>
    /// <exception cref="InvalidDataException">The generated PNG has the wrong chunk order.</exception>
    private static PngChunk ReadExpectedChunk(ReadOnlySpan<byte> source, ref int position, uint type, CancellationToken cancellationToken)
    {
        var chunk = PngChunk.Read(source, ref position, cancellationToken);
        return chunk.Type == type ? chunk : throw new InvalidDataException("Unexpected generated APNG chunk.");
    }

    /// <summary>Counts fdAT and checks the shared sequence across fcTL and fdAT.</summary>
    /// <param name="source">The complete generated datastream.</param>
    /// <param name="cancellationToken">Cancels chunk validation.</param>
    /// <returns>The number of fdAT chunks.</returns>
    /// <exception cref="InvalidDataException">The sequence contains a gap or duplicate.</exception>
    private static int CountSequencedPayloads(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var position = PngImage.SignatureLength;
        var expected = 0U;
        var count = 0;
        while (position < source.Length)
        {
            var chunk = PngChunk.Read(source, ref position, cancellationToken);
            if (chunk.Type is not (PngAnimationReader.FrameControl or PngAnimationReader.FrameData))
            {
                continue;
            }

            if (BinaryPrimitives.ReadUInt32BigEndian(chunk.Data(source)) != expected)
            {
                throw new InvalidDataException("The generated APNG sequence is not consecutive.");
            }

            expected++;
            if (chunk.Type == PngAnimationReader.FrameData)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>A generated two-frame animation.</summary>
    /// <param name="Size">The shared frame dimensions.</param>
    /// <param name="Pixels">Both frames' packed RGBA8 bytes.</param>
    /// <param name="FirstDelay">The first duration in milliseconds.</param>
    /// <param name="SecondDelay">The second duration in milliseconds.</param>
    private sealed record Sample(ImageSize Size, byte[] Pixels, int FirstDelay, int SecondDelay);
}
