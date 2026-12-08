// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks PNG Third Edition rectangles, compositing, and the independent still image.</summary>
public sealed class PngAnimationRectangleTests
{
    /// <summary>The width of the three-pixel operation canvas.</summary>
    private const int Width = 3;

    /// <summary>An opaque red pixel.</summary>
    private const uint Red = 0xFF0000FF;

    /// <summary>An opaque green pixel.</summary>
    private const uint Green = 0xFF00FF00;

    /// <summary>An opaque blue pixel.</summary>
    private const uint Blue = 0xFFFF0000;

    /// <summary>White with an alpha of 128.</summary>
    private const uint HalfWhite = 0x80FFFFFF;

    /// <summary>Half-white composited over opaque red in the stored sample space.</summary>
    private const uint Pink = 0xFF8080FF;

    /// <summary>The first byte of the horizontal offset in fcTL.</summary>
    private const int LeftOffset = 12;

    /// <summary>The disposal operation byte in fcTL.</summary>
    private const int DisposalOffset = 24;

    /// <summary>The blend operation byte in fcTL.</summary>
    private const int BlendOffset = DisposalOffset + 1;

    /// <summary>Checks both IDAT placements and all canvas operations in plain and Adam7 output.</summary>
    /// <param name="poster">Whether IDAT is separate from the frame sequence.</param>
    /// <param name="interlaced">Whether each image uses Adam7.</param>
    /// <param name="token">Cancels encoding or decoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task Encode_Rectangles_ReplaysDisplayOperations(bool poster, bool interlaced, CancellationToken token)
    {
        const int Right = Width - 1;
        var canvas = new ImageSize(Width, 1);
        var tile = new ImageSize(1, 1);
        var first = Pixels([0, Red, 0]);
        var still = poster ? Pixels([Blue, Blue, Blue]) : first;
        PngAnimationRectangle[] frames =
        [
            poster
                ? new(Pixels([Red]), tile, 1, 0, default, PngFrameBlend.Source, PngFrameDisposal.Previous)
                : new(first, canvas, 0, 0, default, PngFrameBlend.Source, PngFrameDisposal.Previous),
            new(Pixels([Blue, Red, Blue]), canvas, 0, 0, default, PngFrameBlend.Source, PngFrameDisposal.Keep),
            new(Pixels([HalfWhite]), tile, 1, 0, default, PngFrameBlend.Over, PngFrameDisposal.Previous),
            new(Pixels([Green]), tile, 0, 0, default, PngFrameBlend.Source, PngFrameDisposal.Background),
            new(Pixels([Green]), tile, Right, 0, default, PngFrameBlend.Source, PngFrameDisposal.Keep),
        ];

        var encoded = Encode(frames, canvas, poster ? still : [], interlaced, token);
        var output = new byte[canvas.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(encoded, output, token);
        await Assert.That(output.AsSpan().SequenceEqual(still)).IsTrue();
        await Assert.That(ImageFrames.GetCount(encoded.Span, token)).IsEqualTo(frames.Length);
        await Assert.That(CheckControls(encoded.Span, poster, token)).IsTrue();
        await AssertDisplaysAsync(encoded, canvas, token);
    }

    /// <summary>Rejects invalid bounds, undefined wire operations, or incomplete input before writing.</summary>
    /// <param name="x">The replacement left offset for the later frame.</param>
    /// <param name="blend">The replacement compositing operation.</param>
    /// <param name="disposal">The replacement disposal operation.</param>
    /// <param name="token">Cancels validation.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(-1, PngFrameBlend.Source, PngFrameDisposal.Keep)]
    [Arguments(int.MaxValue, PngFrameBlend.Source, PngFrameDisposal.Keep)]
    [Arguments(0, (PngFrameBlend)byte.MaxValue, PngFrameDisposal.Keep)]
    [Arguments(0, PngFrameBlend.Source, (PngFrameDisposal)byte.MaxValue)]
    public async Task Encode_InvalidLaterControl_LeavesWriterUntouched(int x, PngFrameBlend blend, PngFrameDisposal disposal, CancellationToken token)
    {
        var canvas = new ImageSize(1, 1);
        var frame = new PngAnimationRectangle(Pixels([Red]), canvas, 0, 0, default, PngFrameBlend.Source, PngFrameDisposal.Keep);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => PngAnimationEncoder.EncodeRectangles([frame, frame with { X = x, Blend = blend, Disposal = disposal }], canvas, 0, false, writer, token))
            .Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects a small IDAT frame unless a complete still-only canvas is supplied.</summary>
    /// <param name="token">Cancels validation.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_MissingOrPartialDefaultImage_LeavesWriterUntouched(CancellationToken token)
    {
        var canvas = new ImageSize(Width, 1);
        var pixels = Pixels([Red]);
        var frame = new PngAnimationRectangle(pixels, new(1, 1), 0, 0, default, PngFrameBlend.Source, PngFrameDisposal.Keep);
        var writer = new ArrayBufferWriter<byte>();
        await Assert.That(() => PngAnimationEncoder.EncodeRectangles([frame], canvas, 0, false, writer, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PngAnimationEncoder.EncodeWithDefaultImage([], [frame], canvas, 0, false, writer, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PngAnimationEncoder.EncodeWithDefaultImage(pixels, [frame], canvas, 0, false, writer, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects invalid frame metadata even when its chunk checksum is correct.</summary>
    /// <param name="offset">The metadata byte to reject, or -1 to truncate the control.</param>
    /// <param name="token">Cancels encoding or parsing.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(-1)]
    [Arguments(LeftOffset)]
    [Arguments(DisposalOffset)]
    [Arguments(BlendOffset)]
    public async Task GetCount_InvalidFrameControl_RejectsInvalidData(int offset, CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        var frame = new PngAnimationRectangle(Pixels([Red]), size, 0, 0, default, PngFrameBlend.Source, PngFrameDisposal.Keep);
        var valid = Encode([frame], size, [], false, token);
        var position = PngImage.SignatureLength;
        _ = PngChunk.Read(valid.Span, ref position, token);
        _ = PngChunk.Read(valid.Span, ref position, token);
        var start = position;
        var control = PngChunk.Read(valid.Span, ref position, token);
        var payload = control.Data(valid.Span).ToArray();
        if (offset >= 0)
        {
            payload[offset] = byte.MaxValue;
        }

        var malformed = new ArrayBufferWriter<byte>();
        malformed.Write(valid.Span[..start]);
        PngEncodedChunk.Write(malformed, PngAnimationReader.FrameControl, offset < 0 ? payload.AsSpan(0, payload.Length - 1) : payload, token);
        malformed.Write(valid.Span[position..]);
        await Assert.That(() => ImageFrames.GetCount(malformed.WrittenSpan, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks generated RGBA8 rectangles against an independently placed copy of their source pixels.</summary>
    /// <param name="interlaced">Whether the encoded frames use Adam7.</param>
    /// <param name="token">Cancels generation or a round trip.</param>
    /// <returns>The pending generated checks.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_GeneratedOffsetRectangles_MatchIndependentPlacement(bool interlaced, CancellationToken token)
    {
        const int MaximumSide = 17;
        const int Iterations = 96;
        const string Seed = "0N0XIzNsQ0O2";
        var dimensions = Gen.Select(Gen.Int[1, MaximumSide], Gen.Int[1, MaximumSide], static (width, height) => new ImageSize(width, height));
        var inputs = dimensions.SelectMany(static size => Gen.Select(
            Gen.Byte.Array[size.RedGreenBlueAlphaByteCount],
            Gen.Int[0, MaximumSide],
            Gen.Int[0, MaximumSide],
            (pixels, x, y) => new Sample(size, pixels, x, y)));
        await inputs.SampleAsync(input => VerifyGeneratedAsync(input, interlaced, token), seed: Seed, iter: Iterations, threads: 1);
    }

    /// <summary>Checks that the still image does not seed the animation canvas.</summary>
    /// <param name="input">The generated rectangle and offsets.</param>
    /// <param name="interlaced">Whether to write Adam7.</param>
    /// <param name="token">Cancels the round trip.</param>
    /// <returns>The pending assertion.</returns>
    private static async Task VerifyGeneratedAsync(Sample input, bool interlaced, CancellationToken token)
    {
        var (size, bytes, x, y) = input;
        var canvas = new ImageSize(size.Width + x, size.Height + y);
        var output = new byte[canvas.RedGreenBlueAlphaByteCount];
        var stride = canvas.Width * ImageSize.PixelBytes;
        var rowLength = size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < size.Height; row++)
        {
            bytes.AsSpan(row * rowLength, rowLength).CopyTo(output.AsSpan(((row + y) * stride) + (x * ImageSize.PixelBytes)));
        }

        var still = new byte[canvas.RedGreenBlueAlphaByteCount];
        still.AsSpan().Fill(byte.MaxValue);
        var frame = new PngAnimationRectangle(bytes, size, x, y, TimeSpan.FromSeconds(1), PngFrameBlend.Source, PngFrameDisposal.Keep);
        var encoded = Encode([frame], canvas, still, interlaced, token);
        var decoded = new byte[output.Length];
        _ = ImageFrames.Decode(encoded, 0, decoded, token);
        await Assert.That(decoded.AsSpan().SequenceEqual(output)).IsTrue();
        await Assert.That(ImageFrames.GetDelay(encoded.Span, 0, token)).IsEqualTo(frame.Delay);
    }

    /// <summary>Checks each display before disposal against the exact canvas.</summary>
    /// <param name="encoded">The encoded animation.</param>
    /// <param name="canvas">The output dimensions.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task AssertDisplaysAsync(ReadOnlyMemory<byte> encoded, ImageSize canvas, CancellationToken token)
    {
        uint[][] expected = [[0, Red, 0], [Blue, Red, Blue], [Blue, Pink, Blue], [Green, Red, Blue], [0, Red, Green]];
        var decoded = new byte[canvas.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < expected.Length; index++)
        {
            _ = ImageFrames.Decode(encoded, index, decoded, token);
            await Assert.That(decoded.AsSpan().SequenceEqual(Pixels(expected[index]))).IsTrue();
        }
    }

    /// <summary>Checks that only fcTL and fdAT are sequenced and that the first restore is encoded as background.</summary>
    /// <param name="source">The complete APNG.</param>
    /// <param name="poster">Whether the first image chunk precedes the first frame control.</param>
    /// <param name="token">Cancels chunk validation.</param>
    /// <returns>Whether the on-wire order and first frame control match the requested layout.</returns>
    private static bool CheckControls(ReadOnlySpan<byte> source, bool poster, CancellationToken token)
    {
        const int OperationBytes = 2;
        var position = PngImage.SignatureLength;
        _ = PngChunk.Read(source, ref position, token);
        var animation = PngChunk.Read(source, ref position, token);
        var first = PngChunk.Read(source, ref position, token);
        var second = PngChunk.Read(source, ref position, token);
        var control = poster ? second : first;
        return animation.Type == PngAnimationReader.AnimationControl && (poster ? first : second).Type == PngChunk.ImageData
            && control.Type == PngAnimationReader.FrameControl && BinaryPrimitives.ReadUInt32BigEndian(control.Data(source)) == 0
            && control.Data(source)[^OperationBytes] == (byte)PngFrameDisposal.Background;
    }

    /// <summary>Writes packed RGBA8 frames with the requested IDAT placement.</summary>
    /// <param name="frames">The positioned frames.</param>
    /// <param name="size">The logical canvas.</param>
    /// <param name="still">The still-only pixels, or empty for the first frame.</param>
    /// <param name="interlaced">Whether to encode Adam7.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The completed APNG.</returns>
    private static ReadOnlyMemory<byte> Encode(ReadOnlySpan<PngAnimationRectangle> frames, ImageSize size, ReadOnlySpan<byte> still, bool interlaced, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        if (still.IsEmpty)
        {
            PngAnimationEncoder.EncodeRectangles(frames, size, 0, interlaced, writer, token);
        }
        else
        {
            PngAnimationEncoder.EncodeWithDefaultImage(still, frames, size, 0, interlaced, writer, token);
        }

        return writer.WrittenMemory;
    }

    /// <summary>Packs the expected RGBA bytes without using codec code.</summary>
    /// <param name="source">The pixels in little-endian RGBA order.</param>
    /// <returns>The packed raster.</returns>
    private static byte[] Pixels(ReadOnlySpan<uint> source)
    {
        var bytes = new byte[source.Length * sizeof(uint)];
        for (var index = 0; index < source.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(index * sizeof(uint)), source[index]);
        }

        return bytes;
    }

    /// <summary>A generated positioned rectangle.</summary>
    /// <param name="Size">The rectangle dimensions.</param>
    /// <param name="Pixels">The packed RGBA8 input.</param>
    /// <param name="X">The left offset.</param>
    /// <param name="Y">The top offset.</param>
    private readonly record struct Sample(ImageSize Size, byte[] Pixels, int X, int Y);
}
