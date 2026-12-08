// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.IO.Compression;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks PNG Third Edition §§4.9 and 11.3.6 using generated datastreams.</summary>
public sealed class PngAnimationTests
{
    /// <summary>The number of pixels in the animation's one-row canvas.</summary>
    private const int CanvasWidth = 3;

    /// <summary>The number of frames in the disposal animation.</summary>
    private const int FrameCount = 4;

    /// <summary>The number of generated rectangles and sample values to check.</summary>
    private const int FuzzIterations = 128;

    /// <summary>The time budget for generated cases, in milliseconds.</summary>
    private const int FuzzTimeoutMilliseconds = 30_000;

    /// <summary>Gets the canvas size of the generated fixtures.</summary>
    private static ImageSize Size => new(CanvasWidth, 1);

    /// <summary>Gets an opaque red, green and blue default image.</summary>
    private static ReadOnlySpan<byte> DefaultPixels => [0xFF, 0x00, 0x00, 0xFF, 0x00, 0xFF, 0x00, 0xFF, 0x00, 0x00, 0xFF, 0xFF];

    /// <summary>Gets the IHDR payload for the one-bit indexed fixture.</summary>
    private static ReadOnlySpan<byte> IndexedHeader => [0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x01, 0x03, 0x00, 0x00, 0x00];

    /// <summary>Gets the IHDR payload for the RGB fixture.</summary>
    private static ReadOnlySpan<byte> RedGreenBlueHeader => [0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x08, 0x02, 0x00, 0x00, 0x00];

    /// <summary>Checks base image participation, OVER, SOURCE, and all three disposal operations.</summary>
    /// <param name="index">The animation frame to decode.</param>
    /// <param name="expected">Its exact canvas pixels in hexadecimal.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, "FF0000FF00FF00FF0000FFFF")]
    [Arguments(1, "FF0000FF807F00FF0000FFFF")]
    [Arguments(2, "FF0000FF00FF00FFFFFF0000")]
    [Arguments(3, "FF00FFFF00FF00FF00000000")]
    public async Task DecodeFrame_DefaultIncluded_ReplaysBlendAndDisposal(int index, string expected, CancellationToken cancellationToken)
    {
        var image = WriteDisposalAnimation(FrameCount, 0, cancellationToken);
        await Assert.That(ImageFrames.GetCount(image.Span, cancellationToken)).IsEqualTo(FrameCount);
        var decoded = ImageFrames.Load(image, index, cancellationToken);
        await Assert.That(decoded.Size).IsEqualTo(Size);
        await Assert.That(Convert.ToHexString(decoded.Pixels.Span)).IsEqualTo(expected);
    }

    /// <summary>Checks that the standalone IDAT image is returned only by the still decoder.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeFrame_DefaultExcluded_StartsWithTransparentBlack(CancellationToken cancellationToken)
    {
        var image = WriteExcludedAnimation(1, [0x0B, 0x0C, 0x0D, 0x80], cancellationToken);
        var output = new byte[Size.RedGreenBlueAlphaByteCount];
        await Assert.That(PngImage.Decode(image, output, cancellationToken)).IsEqualTo(Size);
        await Assert.That(output.AsSpan().SequenceEqual(DefaultPixels)).IsTrue();
        output.AsSpan().Clear();
        PngDecoder.OpenPacked(image, cancellationToken).Decode(output, cancellationToken);
        await Assert.That(output.AsSpan().SequenceEqual(DefaultPixels)).IsTrue();
        await Assert.That(PngAnimation.GetFrameCount(image.Span, cancellationToken)).IsEqualTo(1);
        await Assert.That(PngAnimation.DecodeFrame(image, 0, output, cancellationToken)).IsEqualTo(Size);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo("000000000B0C0D8000000000");
    }

    /// <summary>Checks that each Adam7 pass writes only its pixels within an offset frame rectangle.</summary>
    /// <param name="cancellationToken">Cancels generation, compression and decoding.</param>
    /// <returns>A task representing all generated rectangle checks.</returns>
    [Test]
    public async Task DecodeFrame_Adam7OverAtOffset_MatchesOpaqueCanvas(CancellationToken cancellationToken)
    {
        const int MaximumSide = 21;
        const int Iterations = 48;
        var sizes = Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], static (width, height) => new ImageSize(width, height));
        var checkedCases = 0;
        Gen.Select(sizes, Gen.Int, static (size, seed) => new InterlacedSample(size, seed)).Sample(
            sample =>
            {
                checkedCases++;
                return InterlacedMatches(sample, cancellationToken);
            },
            seed: "0000007mYRGG",
            iter: Iterations,
            threads: 1);
        await Assert.That(checkedCases).IsGreaterThanOrEqualTo(Iterations);
    }

    /// <summary>Checks that replay validates earlier frames even when their pixels will not be displayed.</summary>
    /// <param name="badFilter">Whether to use a bad filter instead of an undefined palette index.</param>
    /// <param name="validFrame">Whether the discarded frame uses an index defined by the palette.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the validation check.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    public async Task DecodeFrame_DiscardedFrame_ValidatesImage(bool badFilter, bool validFrame, CancellationToken cancellationToken)
    {
        const int AnimationFrames = 2;
        var writer = OpenHeader(IndexedHeader, cancellationToken);
        WriteAnimationControl(writer, AnimationFrames, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.Palette, badFilter ? [0, 0, 0, 0xFF, 0xFF, 0xFF] : [0, 0, 0], cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.ImageData, Compress([0], cancellationToken), cancellationToken);
        var sequence = 0U;
        var control = new PngFrameControl(new(1, 1), 1, 0, PngFrameControl.Restore, PngFrameControl.Source, 0, 0);
        WriteControl(writer, control, ref sequence, cancellationToken);
        WriteData(writer, Compress(validFrame ? [0] : [0x80], badFilter ? byte.MaxValue : (byte)0, cancellationToken), ref sequence, cancellationToken);
        WriteFrame(writer, control with { Disposal = PngFrameControl.Keep }, [0], ref sequence, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.End, [], cancellationToken);
        var output = new byte[Size.RedGreenBlueAlphaByteCount];
        if (validFrame)
        {
            await Assert.That(ImageFrames.Decode(writer.WrittenMemory, 1, output, cancellationToken)).IsEqualTo(Size);
            await Assert.That(Convert.ToHexString(output)).IsEqualTo("00000000000000FF00000000");
        }
        else
        {
            await Assert.That(() => ImageFrames.Decode(writer.WrittenMemory, 1, output, cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that the opaque OVER fast path is selected only when the layout has no transparent entries.</summary>
    /// <param name="indexed">Whether to use a palette instead of RGB samples.</param>
    /// <param name="transparent">Whether the foreground blue is transparent.</param>
    /// <param name="cancellationToken">Cancels fixture generation and decoding.</param>
    /// <returns>A task representing the exact canvas comparison.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task DecodeFrame_OverWithOptionalTransparency_PreservesVisibleSamples(bool indexed, bool transparent, CancellationToken cancellationToken)
    {
        const int AnimationFrames = 2;
        const string Red = "FF0000FF";
        const string Blue = "0000FFFF";
        var writer = OpenHeader(indexed ? IndexedHeader : RedGreenBlueHeader, cancellationToken);
        WriteAnimationControl(writer, AnimationFrames, cancellationToken);
        if (indexed)
        {
            PngEncodedChunk.Write(writer, PngChunk.Palette, [0xFF, 0, 0, 0, 0, 0xFF], cancellationToken);
        }

        if (transparent)
        {
            PngEncodedChunk.Write(writer, PngChunk.Transparency, indexed ? [0xFF, 0] : [0, 0, 0, 0, 0, 0xFF], cancellationToken);
        }

        var sequence = 0U;
        WriteControl(writer, new(Size, 0, 0, PngFrameControl.Keep, PngFrameControl.Source, 0, 0), ref sequence, cancellationToken);
        var background = Compress(indexed ? [0] : [0xFF, 0, 0, 0xFF, 0, 0, 0xFF, 0, 0], cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.ImageData, background, cancellationToken);
        var foreground = new PngFrameControl(new(1, 1), 1, 0, PngFrameControl.Keep, PngFrameControl.Over, 0, 0);
        WriteFrame(writer, foreground, indexed ? [0x80] : [0, 0, 0xFF], ref sequence, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.End, [], cancellationToken);
        var output = new byte[Size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageFrames.Decode(writer.WrittenMemory, 1, output, cancellationToken)).IsEqualTo(Size);
        await Assert.That(Convert.ToHexString(output)).IsEqualTo(Red + (transparent ? Red : Blue) + Red);
    }

    /// <summary>Checks that changing frame height cannot increase the row scratch requirement.</summary>
    /// <param name="mode">The row operation.</param>
    /// <param name="bytes">The expected scratch bytes for a four-pixel RGBA8 row.</param>
    /// <returns>A task representing the workspace checks.</returns>
    [Test]
    [Arguments((int)PngRowMode.Copy, 34)]
    [Arguments((int)PngRowMode.Over, 50)]
    [Arguments((int)PngRowMode.Validate, 17)]
    public async Task Scratch_TallFrame_DependsOnlyOnWidth(int mode, int bytes)
    {
        const int Width = 4;
        var header = new PngHeader(new(Width, 1), PngHeader.ByteBits, PngHeader.RedGreenBlueAlpha, Interlaced: true);
        await Assert.That(PngStreamingScanlines.GetScratchLength(header, (PngRowMode)mode, 0)).IsEqualTo(bytes);
        await Assert.That(PngStreamingScanlines.GetScratchLength(header with { Size = new(Width, int.MaxValue) }, (PngRowMode)mode, 0)).IsEqualTo(bytes);
    }

    /// <summary>Checks the §5.6 lattice order, where the first fcTL and acTL may be exchanged before IDAT.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeFrame_ControlBeforeAnimationDeclaration_DecodesDefaultFrame(CancellationToken cancellationToken)
    {
        var writer = OpenHeader(cancellationToken);
        var sequence = 0U;
        WriteControl(writer, new(Size, 0, 0, PngFrameControl.Keep, PngFrameControl.Source, 0, 0), ref sequence, cancellationToken);
        WriteAnimationControl(writer, 1, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.ImageData, Compress(DefaultPixels, cancellationToken), cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.End, [], cancellationToken);
        var output = new byte[Size.RedGreenBlueAlphaByteCount];
        await Assert.That(PngAnimation.DecodeFrame(writer.WrittenMemory, 0, output, cancellationToken)).IsEqualTo(Size);
        await Assert.That(output.AsSpan().SequenceEqual(DefaultPixels)).IsTrue();
    }

    /// <summary>Checks the default denominator, explicit denominator and the absence of a delay on a still image.</summary>
    /// <param name="cancellationToken">Cancels fixture encoding and metadata scanning.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetDelay_FrameControl_UsesEncodedFraction(CancellationToken cancellationToken)
    {
        const long RoundedThirdSecond = 3_333_333;
        const int DefaultDelayMilliseconds = 70;
        var image = WriteDisposalAnimation(FrameCount, 0, cancellationToken);
        await Assert.That(ImageFrames.GetDelay(image.Span, 0, cancellationToken)).IsEqualTo(TimeSpan.FromMilliseconds(DefaultDelayMilliseconds));
        await Assert.That(ImageFrames.GetDelay(image.Span, 1, cancellationToken)).IsEqualTo(TimeSpan.FromTicks(RoundedThirdSecond));
        await Assert.That(ImageFrames.GetDelay(image.Span, FrameCount - 1, cancellationToken)).IsEqualTo(TimeSpan.Zero);
        await Assert.That(() => ImageFrames.GetDelay(image.Span, FrameCount, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Checks file frame loading by signature rather than path extension.</summary>
    /// <param name="cancellationToken">Cancels file writes and reads.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task LoadFrameAsync_ApngFile_ReturnsCompositedCanvas(CancellationToken cancellationToken)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "animation.bin");
            await File.WriteAllBytesAsync(path, WriteDisposalAnimation(FrameCount, 0, cancellationToken), cancellationToken).ConfigureAwait(false);
            var frame = await ImageFiles.LoadFrameAsync(path, FrameCount - 1, cancellationToken).ConfigureAwait(false);
            await Assert.That(frame.Size).IsEqualTo(Size);
            await Assert.That(Convert.ToHexString(frame.Pixels.Span)).IsEqualTo("FF00FFFF00FF00FF00000000");
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks that a normal PNG exposes its still image at frame zero.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeFrame_NoAnimationControl_UsesStillImage(CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        PngEncoder.Encode(DefaultPixels, Size, writer, cancellationToken);
        var output = new byte[Size.RedGreenBlueAlphaByteCount];
        await Assert.That(PngAnimation.GetFrameCount(writer.WrittenSpan, cancellationToken)).IsEqualTo(1);
        await Assert.That(ImageFrames.GetDelay(writer.WrittenSpan, 0, cancellationToken)).IsEqualTo(TimeSpan.Zero);
        await Assert.That(PngAnimation.DecodeFrame(writer.WrittenMemory, 0, output, cancellationToken)).IsEqualTo(Size);
        await Assert.That(output.AsSpan().SequenceEqual(DefaultPixels)).IsTrue();
        await Assert.That(() => PngAnimation.DecodeFrame(writer.WrittenMemory, 1, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects count mismatches and bad sequence numbers without changing the still decoder.</summary>
    /// <param name="count">The declared frame count.</param>
    /// <param name="sequence">The sequence number of the first frame control.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(FrameCount + 1, 0U)]
    [Arguments(FrameCount, 1U)]
    [Arguments(0, 0U)]
    public async Task GetFrameCount_MalformedAnimation_RejectsOnlyAnimation(int count, uint sequence, CancellationToken cancellationToken)
    {
        var image = WriteDisposalAnimation(count, sequence, cancellationToken);
        var output = new byte[Size.RedGreenBlueAlphaByteCount];
        await Assert.That(() => PngAnimation.GetFrameCount(image.Span, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(PngImage.Decode(image, output, cancellationToken)).IsEqualTo(Size);
        await Assert.That(output.AsSpan().SequenceEqual(DefaultPixels)).IsTrue();
    }

    /// <summary>Checks that fdAT needs an earlier fcTL even when the bytes and CRC are valid.</summary>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetFrameCount_DataBeforeFrameControl_RejectsAnimation(CancellationToken cancellationToken)
    {
        var writer = OpenAnimation(1, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.ImageData, Compress(DefaultPixels, cancellationToken), cancellationToken);
        var sequence = 0U;
        WriteData(writer, Compress(DefaultPixels, cancellationToken), ref sequence, cancellationToken);
        WriteControl(writer, new(Size, 0, 0, PngFrameControl.Keep, PngFrameControl.Source, 0, 0), ref sequence, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.End, [], cancellationToken);
        await Assert.That(() => PngAnimation.GetFrameCount(writer.WrittenSpan, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks opaque and transparent vector-size groups followed by a partial-alpha pixel.</summary>
    /// <param name="cancellationToken">Cancels compositing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DrawOver_VectorGroupsAndTail_CompositesExactSamples(CancellationToken cancellationToken)
    {
        const string Red = "FF0000FF";
        const string Green = "00FF00FF";
        const string Transparent = "12345600";
        var target = Convert.FromHexString(Red + Red + Red + Red + Red + Red + Red + Red + Red);
        var source = Convert.FromHexString($"{Green}{Green}{Green}{Green}{Transparent}{Transparent}{Transparent}{Transparent}00FF0080");
        cancellationToken.ThrowIfCancellationRequested();
        PngFrameComposite.DrawOver(source, target, ImageSize.PixelBytes);
        await Assert.That(Convert.ToHexString(target)).IsEqualTo($"{Green}{Green}{Green}{Green}{Red}{Red}{Red}{Red}7F8000FF");
    }

    /// <summary>Checks rounded colour and alpha at every pair of source and destination opacities.</summary>
    /// <param name="cancellationToken">Cancels the numeric check.</param>
    /// <returns>A task representing all opacity pairs.</returns>
    [Test]
    public async Task DrawOver_AllAlphaPairs_MatchesIntegerRounding(CancellationToken cancellationToken)
    {
        const int Alpha = ImageSize.PixelBytes - 1;
        const int Opacities = byte.MaxValue + 1;
        var source = new byte[Opacities * Opacities * ImageSize.PixelBytes];
        var target = new byte[source.Length];
        var expected = new byte[source.Length];
        var random = new SeededRandom(0x3ABC);
        random.NextBytes(source);
        random.NextBytes(target);
        for (var from = 0; from < Opacities; from++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var to = 0; to < Opacities; to++)
            {
                var offset = ((from * Opacities) + to) * ImageSize.PixelBytes;
                var foreground = source.AsSpan(offset, ImageSize.PixelBytes);
                var background = target.AsSpan(offset, ImageSize.PixelBytes);
                foreground[Alpha] = (byte)from;
                background[Alpha] = (byte)to;
                ReferenceOver(foreground, background, expected.AsSpan(offset, ImageSize.PixelBytes));
            }
        }

        PngFrameComposite.DrawOver(source, target, ImageSize.PixelBytes);
        await Assert.That(target.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks arbitrary source channel values at every valid one-pixel horizontal offset.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Timeout(FuzzTimeoutMilliseconds)]
    public async Task DecodeFrame_GeneratedSourcePixels_ChangesOnlyItsRectangle(CancellationToken cancellationToken)
    {
        const string Seed = "0N0XIzNsQ0O2";
        var verified = 0;
        Gen.Select(Gen.Int[0, CanvasWidth - 1], Gen.Byte.Array[ImageSize.PixelBytes], static (x, pixel) => new Sample(x, pixel))
            .Sample(
                sample =>
                {
                    var image = WriteExcludedAnimation(sample.X, sample.Pixel, cancellationToken);
                    var expected = new byte[Size.RedGreenBlueAlphaByteCount];
                    sample.Pixel.CopyTo(expected.AsSpan(sample.X * ImageSize.PixelBytes));
                    var actual = new byte[expected.Length];
                    verified++;
                    return PngAnimation.DecodeFrame(image, 0, actual, cancellationToken) == Size && actual.AsSpan().SequenceEqual(expected);
                },
                seed: Seed,
                iter: FuzzIterations,
                threads: 1);
        await Assert.That(verified).IsGreaterThanOrEqualTo(FuzzIterations);
    }

    /// <summary>Builds a frame sequence whose surviving canvas can be computed exactly by hand.</summary>
    /// <param name="count">The declared frame count.</param>
    /// <param name="sequence">The starting sequence number.</param>
    /// <param name="cancellationToken">Cancels fixture generation.</param>
    /// <returns>The encoded animation.</returns>
    private static ReadOnlyMemory<byte> WriteDisposalAnimation(int count, uint sequence, CancellationToken cancellationToken)
    {
        var writer = OpenAnimation(count, cancellationToken);
        const ushort DefaultDelay = 7;
        const ushort DelayDenominator = 3;
        WriteControl(writer, new(Size, 0, 0, PngFrameControl.Keep, PngFrameControl.Source, DefaultDelay, 0), ref sequence, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.ImageData, Compress(DefaultPixels, cancellationToken), cancellationToken);
        var pixel = new ImageSize(1, 1);
        WriteFrame(writer, new(pixel, 1, 0, PngFrameControl.Restore, PngFrameControl.Over, 1, DelayDenominator), [0xFF, 0x00, 0x00, 0x80], ref sequence, cancellationToken);
        WriteFrame(writer, new(pixel, 0x02, 0, PngFrameControl.Clear, PngFrameControl.Source, 0, 0), [0xFF, 0xFF, 0x00, 0x00], ref sequence, cancellationToken);
        WriteFrame(writer, new(pixel, 0, 0, PngFrameControl.Keep, PngFrameControl.Source, 0, 0), [0xFF, 0x00, 0xFF, 0xFF], ref sequence, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.End, [], cancellationToken);
        return writer.WrittenMemory;
    }

    /// <summary>Builds a one-frame animation with its own compressed payload, separate from the default image.</summary>
    /// <param name="x">The horizontal position of the frame.</param>
    /// <param name="pixel">The packed source pixel.</param>
    /// <param name="cancellationToken">Cancels fixture generation.</param>
    /// <returns>The encoded animation.</returns>
    private static ReadOnlyMemory<byte> WriteExcludedAnimation(int x, ReadOnlySpan<byte> pixel, CancellationToken cancellationToken)
    {
        var writer = OpenAnimation(1, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.ImageData, Compress(DefaultPixels, cancellationToken), cancellationToken);
        var sequence = 0U;
        WriteFrame(writer, new(new(1, 1), x, 0, PngFrameControl.Keep, PngFrameControl.Source, 0, 0), pixel, ref sequence, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.End, [], cancellationToken);
        return writer.WrittenMemory;
    }

    /// <summary>Writes the signature, canvas header and animation control.</summary>
    /// <param name="count">The declared frame count.</param>
    /// <param name="cancellationToken">Cancels chunk writes.</param>
    /// <returns>A writer positioned after acTL.</returns>
    private static ArrayBufferWriter<byte> OpenAnimation(int count, CancellationToken cancellationToken)
    {
        var writer = OpenHeader(cancellationToken);
        WriteAnimationControl(writer, count, cancellationToken);
        return writer;
    }

    /// <summary>Builds an Adam7 animation and compares the replay with a packed integer reference.</summary>
    /// <param name="sample">The generated frame shape and pixel seed.</param>
    /// <param name="cancellationToken">Cancels generation and replay.</param>
    /// <returns>Whether every canvas byte matches.</returns>
    private static bool InterlacedMatches(InterlacedSample sample, CancellationToken cancellationToken)
    {
        const int ExtraWidth = 5;
        const int ExtraHeight = 3;
        const int OffsetX = 2;
        const int Alpha = ImageSize.PixelBytes - 1;
        var canvas = new ImageSize(sample.Size.Width + ExtraWidth, sample.Size.Height + ExtraHeight);
        var background = new byte[canvas.RedGreenBlueAlphaByteCount];
        var foreground = new byte[sample.Size.RedGreenBlueAlphaByteCount];
        var random = new SeededRandom(sample.Seed);
        random.NextBytes(background);
        random.NextBytes(foreground);
        for (var offset = Alpha; offset < background.Length; offset += ImageSize.PixelBytes)
        {
            background[offset] = byte.MaxValue;
        }

        var control = new PngFrameControl(sample.Size, OffsetX, 1, PngFrameControl.Keep, PngFrameControl.Over, 0, 0);
        var animation = EncodeInterlaced(canvas, background, foreground, in control, cancellationToken);
        var output = new byte[canvas.RedGreenBlueAlphaByteCount];
        var expected = background.ToArray();
        OverlayReference(expected, foreground, canvas.Width, in control);
        return ImageFrames.Decode(animation, 1, output, cancellationToken) == canvas && output.AsSpan().SequenceEqual(expected);
    }

    /// <summary>Assembles a two-frame APNG from independent Adam7 scanline sequences.</summary>
    /// <param name="canvas">The complete canvas dimensions.</param>
    /// <param name="background">The first frame pixels.</param>
    /// <param name="foreground">The second frame pixels.</param>
    /// <param name="control">The foreground rectangle and operations.</param>
    /// <param name="cancellationToken">Cancels fixture generation.</param>
    /// <returns>The complete APNG bytes.</returns>
    private static ReadOnlyMemory<byte> EncodeInterlaced(
        ImageSize canvas,
        byte[] background,
        byte[] foreground,
        in PngFrameControl control,
        CancellationToken cancellationToken)
    {
        const int AnimationFrames = 2;
        var still = new ArrayBufferWriter<byte>();
        PngEncoder.Encode(background, canvas, interlaced: true, still, cancellationToken);
        var position = PngImage.SignatureLength;
        var header = PngChunk.Read(still.WrittenSpan, ref position, cancellationToken);
        var writer = OpenHeader(header.Data(still.WrittenSpan), cancellationToken);
        var sequence = 0U;
        WriteAnimationControl(writer, AnimationFrames, cancellationToken);
        WriteControl(writer, new(canvas, 0, 0, PngFrameControl.Keep, PngFrameControl.Source, 0, 0), ref sequence, cancellationToken);
        WriteEncodedData(writer, still.WrittenSpan, position, defaultImage: true, ref sequence, cancellationToken);
        still.ResetWrittenCount();
        PngEncoder.Encode(foreground, control.Size, interlaced: true, still, cancellationToken);
        position = PngImage.SignatureLength;
        _ = PngChunk.Read(still.WrittenSpan, ref position, cancellationToken);
        WriteControl(writer, control, ref sequence, cancellationToken);
        WriteEncodedData(writer, still.WrittenSpan, position, defaultImage: false, ref sequence, cancellationToken);
        PngEncodedChunk.Write(writer, PngChunk.End, [], cancellationToken);
        return writer.WrittenMemory;
    }

    /// <summary>Copies encoded still chunks as either the default image or one independent animation frame.</summary>
    /// <param name="writer">The animation being built.</param>
    /// <param name="encoded">The standalone encoded PNG.</param>
    /// <param name="position">The first byte after its image header.</param>
    /// <param name="defaultImage">Whether to preserve the IDAT chunk type.</param>
    /// <param name="sequence">The next animation sequence number.</param>
    /// <param name="cancellationToken">Cancels fixture generation.</param>
    private static void WriteEncodedData(
        ArrayBufferWriter<byte> writer,
        ReadOnlySpan<byte> encoded,
        int position,
        bool defaultImage,
        ref uint sequence,
        CancellationToken cancellationToken)
    {
        var chunk = PngChunk.Read(encoded, ref position, cancellationToken);
        while (chunk.Type == PngChunk.ImageData)
        {
            if (defaultImage)
            {
                PngEncodedChunk.Write(writer, PngChunk.ImageData, chunk.Data(encoded), cancellationToken);
            }
            else
            {
                WriteData(writer, chunk.Data(encoded), ref sequence, cancellationToken);
            }

            chunk = PngChunk.Read(encoded, ref position, cancellationToken);
        }
    }

    /// <summary>Blends a packed rectangle into its location on a canvas without using the codec compositor.</summary>
    /// <param name="canvas">The output canvas initially containing the background.</param>
    /// <param name="source">The foreground rectangle.</param>
    /// <param name="canvasWidth">The canvas width in pixels.</param>
    /// <param name="control">The foreground rectangle position and size.</param>
    private static void OverlayReference(byte[] canvas, byte[] source, int canvasWidth, in PngFrameControl control)
    {
        for (var y = 0; y < control.Size.Height; y++)
        {
            for (var x = 0; x < control.Size.Width; x++)
            {
                var foreground = source.AsSpan(((y * control.Size.Width) + x) * ImageSize.PixelBytes, ImageSize.PixelBytes);
                var offset = ((((control.Y + y) * canvasWidth) + control.X) + x) * ImageSize.PixelBytes;
                var background = canvas.AsSpan(offset, ImageSize.PixelBytes);
                ReferenceOver(foreground, background, background);
            }
        }
    }

    /// <summary>Computes straight-alpha OVER by dividing exact integer numerators.</summary>
    /// <param name="foreground">The foreground pixel.</param>
    /// <param name="background">The background pixel.</param>
    /// <param name="result">The expected result, which may alias the background.</param>
    private static void ReferenceOver(ReadOnlySpan<byte> foreground, ReadOnlySpan<byte> background, Span<byte> result)
    {
        const int Alpha = ImageSize.PixelBytes - 1;
        var front = foreground[Alpha];
        if (front == 0)
        {
            background.CopyTo(result);
            return;
        }

        var back = background[Alpha] * (byte.MaxValue - front);
        var denominator = (front * byte.MaxValue) + back;
        for (var channel = 0; channel < Alpha; channel++)
        {
            var numerator = (foreground[channel] * front * byte.MaxValue) + (background[channel] * back);
            result[channel] = (byte)((numerator + (denominator / sizeof(ushort))) / denominator);
        }

        result[Alpha] = (byte)((denominator + (byte.MaxValue / sizeof(ushort))) / byte.MaxValue);
    }

    /// <summary>Writes the still PNG structure before the first ancillary chunk.</summary>
    /// <param name="cancellationToken">Cancels the header write.</param>
    /// <returns>A writer positioned after IHDR.</returns>
    private static ArrayBufferWriter<byte> OpenHeader(CancellationToken cancellationToken) =>
        OpenHeader([0x00, 0x00, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01, 0x08, 0x06, 0x00, 0x00, 0x00], cancellationToken);

    /// <summary>Writes a PNG signature and a custom image header.</summary>
    /// <param name="header">The exact IHDR payload.</param>
    /// <param name="cancellationToken">Cancels the header write.</param>
    /// <returns>A writer positioned after IHDR.</returns>
    private static ArrayBufferWriter<byte> OpenHeader(ReadOnlySpan<byte> header, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        writer.Write(signature);
        PngEncodedChunk.Write(writer, PngChunk.Header, header, cancellationToken);
        return writer;
    }

    /// <summary>Declares the number of frames and infinite playback.</summary>
    /// <param name="writer">The APNG writer.</param>
    /// <param name="count">The declared frame count.</param>
    /// <param name="cancellationToken">Cancels the acTL chunk write.</param>
    private static void WriteAnimationControl(ArrayBufferWriter<byte> writer, int count, CancellationToken cancellationToken)
    {
        Span<byte> control = stackalloc byte[sizeof(ulong)];
        control.Clear();
        BinaryPrimitives.WriteInt32BigEndian(control, count);
        PngEncodedChunk.Write(writer, PngAnimationReader.AnimationControl, control, cancellationToken);
    }

    /// <summary>Writes frame control and splits an fdAT zlib payload, interleaving an ignored ancillary chunk.</summary>
    /// <param name="writer">The PNG writer.</param>
    /// <param name="control">The rectangle and compositing operations.</param>
    /// <param name="pixels">The one-row frame's packed pixels.</param>
    /// <param name="sequence">The next fcTL/fdAT sequence number.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    private static void WriteFrame(ArrayBufferWriter<byte> writer, PngFrameControl control, ReadOnlySpan<byte> pixels, ref uint sequence, CancellationToken cancellationToken)
    {
        const uint IgnoredChunk = 0x76704167;
        WriteControl(writer, control, ref sequence, cancellationToken);
        var payload = Compress(pixels, cancellationToken);
        WriteData(writer, payload.AsSpan(0, 1), ref sequence, cancellationToken);
        PngEncodedChunk.Write(writer, IgnoredChunk, [], cancellationToken);
        WriteData(writer, [], ref sequence, cancellationToken);
        WriteData(writer, payload.AsSpan(1), ref sequence, cancellationToken);
    }

    /// <summary>Writes the frame's fcTL chunk.</summary>
    /// <param name="writer">The PNG writer.</param>
    /// <param name="control">The frame to describe.</param>
    /// <param name="sequence">The next fcTL/fdAT sequence number.</param>
    /// <param name="cancellationToken">Cancels the chunk write.</param>
    private static void WriteControl(ArrayBufferWriter<byte> writer, PngFrameControl control, ref uint sequence, CancellationToken cancellationToken)
    {
        const int ControlLength = 26;
        const int Height = 8;
        const int X = 12;
        const int Y = 16;
        const int Delay = 20;
        const int Disposal = 24;
        Span<byte> data = stackalloc byte[ControlLength];
        data.Clear();
        BinaryPrimitives.WriteUInt32BigEndian(data, sequence);
        BinaryPrimitives.WriteInt32BigEndian(data[sizeof(uint)..], control.Size.Width);
        BinaryPrimitives.WriteInt32BigEndian(data[Height..], control.Size.Height);
        BinaryPrimitives.WriteInt32BigEndian(data[X..], control.X);
        BinaryPrimitives.WriteInt32BigEndian(data[Y..], control.Y);
        BinaryPrimitives.WriteUInt16BigEndian(data[Delay..], control.DelayNumerator);
        BinaryPrimitives.WriteUInt16BigEndian(data[(Delay + sizeof(ushort))..], control.DelayDenominator);
        data[Disposal] = control.Disposal;
        data[^1] = control.Blend;
        PngEncodedChunk.Write(writer, PngAnimationReader.FrameControl, data, cancellationToken);
        sequence++;
    }

    /// <summary>Writes one fdAT, prefixing its sequence number.</summary>
    /// <param name="writer">The PNG writer.</param>
    /// <param name="payload">A slice of compressed data.</param>
    /// <param name="sequence">The next fcTL/fdAT sequence number.</param>
    /// <param name="cancellationToken">Cancels the chunk write.</param>
    private static void WriteData(ArrayBufferWriter<byte> writer, ReadOnlySpan<byte> payload, ref uint sequence, CancellationToken cancellationToken)
    {
        var data = new byte[sizeof(uint) + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(data, sequence);
        payload.CopyTo(data.AsSpan(sizeof(uint)));
        PngEncodedChunk.Write(writer, PngAnimationReader.FrameData, data, cancellationToken);
        sequence++;
    }

    /// <summary>Creates a zlib stream for one unfiltered row independently of PNG encoding.</summary>
    /// <param name="pixels">The raw sample bytes.</param>
    /// <param name="cancellationToken">Cancels fixture generation.</param>
    /// <returns>The compressed scanline.</returns>
    private static byte[] Compress(ReadOnlySpan<byte> pixels, CancellationToken cancellationToken) => Compress(pixels, 0, cancellationToken);

    /// <summary>Creates a zlib member containing a row with an explicit filter byte.</summary>
    /// <param name="pixels">The raw sample bytes.</param>
    /// <param name="filter">The filter or malformed filter tag.</param>
    /// <param name="cancellationToken">Cancels fixture generation.</param>
    /// <returns>The compressed scanline.</returns>
    private static byte[] Compress(ReadOnlySpan<byte> pixels, byte filter, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var payload = new MemoryStream();
        using (var zlib = new ZLibStream(payload, CompressionLevel.NoCompression, leaveOpen: true))
        {
            zlib.WriteByte(filter);
            zlib.Write(pixels);
        }

        return payload.ToArray();
    }

    /// <summary>The dimensions and sample seed for a generated Adam7 foreground frame.</summary>
    /// <param name="Size">The foreground dimensions.</param>
    /// <param name="Seed">The sample seed.</param>
    private readonly record struct InterlacedSample(ImageSize Size, int Seed);

    /// <summary>A generated source pixel and its placement.</summary>
    /// <param name="X">The horizontal position.</param>
    /// <param name="Pixel">The packed RGBA bytes.</param>
    private sealed record Sample(int X, byte[] Pixel);
}
