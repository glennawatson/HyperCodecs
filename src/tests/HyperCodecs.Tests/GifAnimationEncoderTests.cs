// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Gif;

namespace HyperCodecs.Tests;

/// <summary>Checks GIF89a animation framing and independently composites generated rectangles.</summary>
public sealed class GifAnimationEncoderTests
{
    /// <summary>The red RGBA sample in little-endian storage.</summary>
    private const uint Red = 0xFF0000FF;

    /// <summary>The green RGBA sample in little-endian storage.</summary>
    private const uint Green = 0xFF00FF00;

    /// <summary>The blue RGBA sample in little-endian storage.</summary>
    private const uint Blue = 0xFFFF0000;

    /// <summary>The matte RGBA sample in little-endian storage.</summary>
    private const uint Matte = 0xFF201810;

    /// <summary>The size of the generated logical screen on each axis.</summary>
    private const int Side = 5;

    /// <summary>The number of bytes of entropy assigned to one generated frame.</summary>
    private const int EntropyBytesPerFrame = 32;

    /// <summary>Matches a hand-built GIF with two local tables, one loop field and one trailer.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_TwoSolidPixels_MatchesWireBytes(CancellationToken token)
    {
        const int FirstDelay = 5;
        const int SecondDelay = 20;
        const ushort Repeats = 0x0123;
        var size = new ImageSize(1, 1);
        GifAnimationFrame[] frames =
        [
            new(Pack([Red]), size, TimeSpan.FromMilliseconds(FirstDelay)),
            new(Pack([Green]), size, TimeSpan.FromMilliseconds(SecondDelay)),
        ];
        var output = new ArrayBufferWriter<byte>();
        GifAnimationEncoder.Encode(frames, size, Repeats, null, output, token);
        ReadOnlySpan<byte> expected =
        [
            .. "GIF89a"u8, 1, 0, 1, 0, 0x70, 0, 0,
            0x21, 0xFF, 0x0B, .. "NETSCAPE2.0"u8, 0x03, 1, 0x23, 0x01, 0,
            0x21, 0xF9, 0x04, 0x08, 1, 0, 0, 0,
            0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0x80, 0xFF, 0, 0, 0, 0, 0,
            0x02, 0x02, 0x44, 1, 0,
            0x21, 0xF9, 0x04, 0x08, 0x02, 0, 0, 0,
            0x2C, 0, 0, 0, 0, 1, 0, 1, 0, 0x80, 0, 0xFF, 0, 0, 0, 0,
            0x02, 0x02, 0x44, 1, 0, 0x3B,
        ];
        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks transparency, offsets, all specified disposals and the global matte.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public Task Encode_PatchesWithMatte_CompositesInOrder(CancellationToken token)
    {
        const uint BackgroundRedGreenBlue = 0x101820;
        const int Width = 3;
        const int Height = 2;
        var canvas = new ImageSize(Width, Height);
        GifAnimationFrame[] frames =
        [
            new(Pack([Red, Red, Red, Red, Red, Red]), canvas, 0, 0, default, GifDisposal.Keep),
            new(Pack([0, Green]), new(Height, 1), 1, 0, default, GifDisposal.RestorePrevious),
            new(Pack([Blue]), new(1, 1), 0, 1, default, GifDisposal.RestoreBackground),
            new(Pack([Green]), new(1, 1), Height, 1, default, GifDisposal.Keep),
        ];
        return VerifyAsync(frames, canvas, BackgroundRedGreenBlue, Matte, token);
    }

    /// <summary>Checks generated local palettes and disposals against a separate canvas implementation.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The generated check.</returns>
    [Test]
    public Task Encode_GeneratedRectangles_MatchReferenceComposition(CancellationToken token)
    {
        const int Count = 4;
        const int Cases = 144;
        const string Seed = "0N0XIzNsQ0O2";
        return Gen.Byte.Array[Count * EntropyBytesPerFrame].SampleAsync(bytes => VerifyGeneratedAsync(bytes, token), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Accepts 256 colours per frame even when the animation needs more colours in total.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public Task Encode_FullLocalPalettes_DoNotShareAColourLimit(CancellationToken token)
    {
        const int Colours = 256;
        var size = new ImageSize(Colours, 1);
        var first = new byte[size.RedGreenBlueAlphaByteCount];
        var second = new byte[size.RedGreenBlueAlphaByteCount];
        const int AlphaAt = ImageSize.PixelBytes - 1;
        for (var index = 0; index < Colours; index++)
        {
            var offset = index * ImageSize.PixelBytes;
            first[offset] = (byte)index;
            first[offset + AlphaAt] = byte.MaxValue;
            second[offset] = (byte)index;
            second[offset + 1] = 1;
            second[offset + AlphaAt] = byte.MaxValue;
        }

        return VerifyAsync([new(first, size, default), new(second, size, default)], size, null, 0, token);
    }

    /// <summary>Encodes a large frame without index storage and reuses the workspace for a small rectangle.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public Task Encode_LargeFrameAndSmallPatch_ComposeWithBoundedScratch(CancellationToken token)
    {
        const int Width = 257;
        const int Height = 256;
        var size = new ImageSize(Width, Height);
        var colours = new uint[size.Width * size.Height];
        colours.AsSpan().Fill(Red);
        GifAnimationFrame[] frames =
        [
            new(Pack(colours), size, 0, 0, default, GifDisposal.Keep),
            new(Pack([Green]), new(1, 1), 0, 0, default, GifDisposal.RestoreBackground),
        ];
        return VerifyAsync(frames, size, null, 0, token);
    }

    /// <summary>Rejects invalid descriptors without appending any bytes.</summary>
    /// <param name="left">The proposed horizontal origin.</param>
    /// <param name="top">The proposed vertical origin.</param>
    /// <param name="width">The proposed frame width.</param>
    /// <param name="delay">The delay in milliseconds.</param>
    /// <param name="disposal">The declared disposal method.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(-1, 0, 1, 0, GifDisposal.Keep)]
    [Arguments(0, -1, 1, 0, GifDisposal.Keep)]
    [Arguments(2, 0, 1, 0, GifDisposal.Keep)]
    [Arguments(0, 2, 1, 0, GifDisposal.Keep)]
    [Arguments(0, 0, 0, 0, GifDisposal.Keep)]
    [Arguments(0, 0, 1, -1, GifDisposal.Keep)]
    [Arguments(0, 0, 1, 655_351, GifDisposal.Keep)]
    [Arguments(0, 0, 1, 0, (GifDisposal)4)]
    public async Task Encode_InvalidDescriptor_LeavesOutputUntouched(int left, int top, int width, int delay, GifDisposal disposal, CancellationToken token)
    {
        const int CanvasSide = 2;
        var output = new ArrayBufferWriter<byte>();
        var frame = new GifAnimationFrame(Pack([Red]), new(width, 1), left, top, TimeSpan.FromMilliseconds(delay), disposal);
        await Assert.That(() => GifAnimationEncoder.Encode([frame], new(CanvasSide, CanvasSide), output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects an empty animation, a mismatched pixel count and a non-RGB background.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_InvalidInputs_LeavesOutputUntouched(CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => GifAnimationEncoder.Encode([], size, output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => GifAnimationEncoder.Encode([new(ReadOnlyMemory<byte>.Empty, size, default)], size, output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => GifAnimationEncoder.Encode([new(Pack([Red]), size, default)], size, 0, uint.MaxValue, output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects partial opacity instead of silently changing a frame's colours.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Encode_FractionalAlpha_RejectsTheFrame(CancellationToken token)
    {
        const uint FractionalRed = 0x800000FF;
        var size = new ImageSize(1, 1);
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => GifAnimationEncoder.Encode([new(Pack([FractionalRed]), size, default)], size, output, token)).Throws<ArgumentException>();
    }

    /// <summary>Does not write the shared GIF headers when an indexed still has an incomplete RGB entry.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task EncodeIndexed_IncompletePaletteEntry_LeavesOutputUntouched(CancellationToken token)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => GifEncoder.EncodeIndexed([0], [0, 0, 0, 0], -1, new(1, 1), output, token)).Throws<ArgumentException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Encodes generated rectangles on a transparent logical screen.</summary>
    /// <param name="bytes">The generated values controlling geometry and pixels.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The pending assertions.</returns>
    private static Task VerifyGeneratedAsync(byte[] bytes, CancellationToken token)
    {
        var frames = new GifAnimationFrame[bytes.Length / EntropyBytesPerFrame];
        for (var index = 0; index < frames.Length; index++)
        {
            frames[index] = MakeFrame(bytes.AsSpan(index * EntropyBytesPerFrame, EntropyBytesPerFrame));
        }

        return VerifyAsync(frames, new(Side, Side), null, 0, token);
    }

    /// <summary>Turns generated bytes into an in-bounds frame with a small exact palette.</summary>
    /// <param name="bytes">The generated descriptor and colours.</param>
    /// <returns>The test frame.</returns>
    private static GifAnimationFrame MakeFrame(ReadOnlySpan<byte> bytes)
    {
        const int WidthAt = 2;
        const int HeightAt = 3;
        const int DisposalAt = 4;
        const int PixelsAt = 5;
        const int CentisecondMilliseconds = 10;
        ReadOnlySpan<uint> palette = [0, Red, Green, Blue];
        var left = bytes[0] % Side;
        var top = bytes[1] % Side;
        var width = 1 + (bytes[WidthAt] % (Side - left));
        var height = 1 + (bytes[HeightAt] % (Side - top));
        var disposal = (GifDisposal)(bytes[DisposalAt] % palette.Length);
        var colours = new uint[width * height];
        for (var index = 0; index < colours.Length; index++)
        {
            colours[index] = palette[bytes[PixelsAt + index] % palette.Length];
        }

        return new(Pack(colours), new(width, height), left, top, TimeSpan.FromMilliseconds(bytes[^1] * CentisecondMilliseconds), disposal);
    }

    /// <summary>Checks the decoded images against a reference composition and tests delay metadata.</summary>
    /// <param name="frames">The test frames.</param>
    /// <param name="size">The logical screen size.</param>
    /// <param name="redGreenBlue">The encoded background, if any.</param>
    /// <param name="backdrop">The expected RGBA background.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task VerifyAsync(GifAnimationFrame[] frames, ImageSize size, uint? redGreenBlue, uint backdrop, CancellationToken token)
    {
        var output = new ArrayBufferWriter<byte>();
        GifAnimationEncoder.Encode(frames, size, null, redGreenBlue, output, token);
        await Assert.That(ImageFrames.GetCount(output.WrittenSpan, token)).IsEqualTo(frames.Length);
        var foreground = new byte[size.RedGreenBlueAlphaByteCount];
        var prior = new uint[size.Width * size.Height];
        prior.AsSpan().Fill(backdrop);
        for (var index = 0; index < frames.Length; index++)
        {
            var shown = (uint[])prior.Clone();
            Overlay(frames[index], size.Width, shown);
            var decoded = ImageFrames.Decode(output.WrittenMemory, index, foreground, token);
            await Assert.That(decoded).IsEqualTo(size);
            await Assert.That(foreground.AsSpan().SequenceEqual(Pack(shown))).IsTrue();
            await Assert.That(ImageFrames.GetDelay(output.WrittenSpan, index, token)).IsEqualTo(frames[index].Delay);
            prior = DisposeFrame(frames[index], size.Width, prior, shown, backdrop);
        }
    }

    /// <summary>Draws nontransparent colours over the reference canvas.</summary>
    /// <param name="frame">The image rectangle.</param>
    /// <param name="stride">The canvas width.</param>
    /// <param name="target">The canvas colours.</param>
    private static void Overlay(in GifAnimationFrame frame, int stride, Span<uint> target)
    {
        for (var row = 0; row < frame.Size.Height; row++)
        {
            for (var col = 0; col < frame.Size.Width; col++)
            {
                var at = ((row * frame.Size.Width) + col) * ImageSize.PixelBytes;
                var colour = BinaryPrimitives.ReadUInt32LittleEndian(frame.Pixels.Span[at..]);
                if (colour != 0)
                {
                    target[((frame.Top + row) * stride) + frame.Left + col] = colour;
                }
            }
        }
    }

    /// <summary>Applies the frame's disposal to the reference canvas.</summary>
    /// <param name="frame">The displayed rectangle.</param>
    /// <param name="stride">The canvas width.</param>
    /// <param name="prior">The canvas before drawing.</param>
    /// <param name="shown">The composited image.</param>
    /// <param name="backdrop">The background pixel.</param>
    /// <returns>The canvas for the following frame.</returns>
    private static uint[] DisposeFrame(in GifAnimationFrame frame, int stride, uint[] prior, uint[] shown, uint backdrop)
    {
        if (frame.Disposal == GifDisposal.RestorePrevious)
        {
            return prior;
        }

        if (frame.Disposal == GifDisposal.RestoreBackground)
        {
            for (var row = 0; row < frame.Size.Height; row++)
            {
                shown.AsSpan(((row + frame.Top) * stride) + frame.Left, frame.Size.Width).Fill(backdrop);
            }
        }

        return shown;
    }

    /// <summary>Packs the reference RGBA words into bytes.</summary>
    /// <param name="colours">The little-endian colour values.</param>
    /// <returns>The packed samples.</returns>
    private static byte[] Pack(ReadOnlySpan<uint> colours)
    {
        var output = new byte[colours.Length * ImageSize.PixelBytes];
        for (var index = 0; index < colours.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(output.AsSpan(index * ImageSize.PixelBytes), colours[index]);
        }

        return output;
    }
}
