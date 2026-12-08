// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks lossless WebP animation framing, frame access and composition.</summary>
public sealed class WebpAnimationTests
{
    /// <summary>Four packed RGBA bytes for opaque white.</summary>
    private const uint White = uint.MaxValue;

    /// <summary>Four packed RGBA bytes for opaque black.</summary>
    private const uint Black = 0xFF000000;

    /// <summary>The native RGBA representation of the animation's blue background.</summary>
    private const uint Blue = 0xFFFF0000;

    /// <summary>The ARGB API value for the same blue colour.</summary>
    private const uint Background = 0xFF0000FF;

    /// <summary>Confirms RIFF backpatching, ANMF duration and use of the alpha feature flag.</summary>
    /// <param name="token">Cancels the operation.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_FromNonzeroPosition_PatchesFormAndTiming(CancellationToken token)
    {
        const int Milliseconds = 37;
        const int LoopCount = 3;
        const int RiffSize = 4;
        const int Features = 20;
        const int LoopAt = 42;
        const int AnimationAlpha = 0x12;
        var size = new ImageSize(1, 1);
        await using var output = new MemoryStream();
        output.WriteByte(0xAB);
        WebpAnimationEncoder.Encode([new(Pack([0x80FFFFFF]), size, TimeSpan.FromMilliseconds(Milliseconds))], size, LoopCount, 0, output, token);
        var stored = output.ToArray();
        var file = stored.AsMemory(1);
        await Assert.That(stored[0]).IsEqualTo((byte)0xAB);
        await Assert.That(output.Position).IsEqualTo((long)stored.Length);
        await Assert.That(BinaryPrimitives.ReadInt32LittleEndian(file.Span[RiffSize..])).IsEqualTo(file.Length - WebpChunk.HeaderBytes);
        await Assert.That(file.Span[Features]).IsEqualTo((byte)AnimationAlpha);
        await Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(file.Span[LoopAt..])).IsEqualTo((ushort)LoopCount);
        await Assert.That(ImageFrames.GetCount(file.Span, token)).IsEqualTo(1);
        await Assert.That(ImageFrames.GetDelay(file.Span, 0, token)).IsEqualTo(TimeSpan.FromMilliseconds(Milliseconds));
    }

    /// <summary>Blends half-white over black in linear light and restores only the patch after display.</summary>
    /// <param name="token">Cancels the operation.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_OverlappingRectangles_UseLinearBlendAndLocalDisposal(CancellationToken token)
    {
        const int Side = 3;
        const int Offset = 2;
        const uint HalfWhite = 0x80FFFFFF;
        const uint Blended = 0xFFBCBCBC;
        var screen = new ImageSize(Side, 1);
        var tile = new ImageSize(1, 1);
        WebpAnimationFrame[] frames =
        [
            new(Pack([Black, Black, Black]), screen, default),
            new(Pack([HalfWhite]), tile, Offset, 0, default, true, true),
            new(Pack([White]), tile, 0, 0, default, false, false),
        ];
        var animation = Encode(frames, screen, Background, token);
        var output = new byte[screen.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageFrames.GetSize(animation, token)).IsEqualTo(screen);
        _ = ImageFrames.Decode(animation, 1, output, token);
        await Assert.That(output.AsSpan().SequenceEqual(Pack([Black, Black, Blended]))).IsTrue();
        _ = ImageFrames.Decode(animation, Offset, output, token);
        await Assert.That(output.AsSpan().SequenceEqual(Pack([White, Black, Blue]))).IsTrue();
    }

    /// <summary>Restores a disposed whole-screen frame before decoding its successor and leaves guards intact.</summary>
    /// <param name="token">Cancels the operation.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_FullDisposal_InitializesBackgroundWithoutReplay(CancellationToken token)
    {
        const int Wide = 4;
        const byte Guard = 0xBD;
        var screen = new ImageSize(Wide, 1);
        WebpAnimationFrame[] frames =
        [
            new(Pack([Black, Black, Black, Black]), screen, 0, 0, default, false, true),
            new(Pack([White]), new(1, 1), 0, 0, default, true, false),
        ];
        var animation = Encode(frames, screen, Background, token);
        var output = new byte[screen.RedGreenBlueAlphaByteCount + 1];
        output[^1] = Guard;
        _ = ImageFrames.Decode(animation, 1, output, token);
        await Assert.That(output.AsSpan(0, screen.RedGreenBlueAlphaByteCount).SequenceEqual(Pack([White, Blue, Blue, Blue]))).IsTrue();
        await Assert.That(output[^1]).IsEqualTo(Guard);
    }

    /// <summary>Composes an opaque vector, an untouched pixel and a fully transparent blend.</summary>
    /// <param name="token">Cancels the operation.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_MixedAlphaRow_PreservesOpaqueAndClearsHiddenTransparentRedGreenBlue(CancellationToken token)
    {
        const int Width = 6;
        const uint Hidden = 0x0000FF00;
        var size = new ImageSize(Width, 1);
        WebpAnimationFrame[] frames =
        [
            new(Pack([Black, Black, Black, Black, Blue, Hidden]), size, default),
            new(Pack([White, White, White, White, Hidden, Hidden]), size, 0, 0, default, true, false),
        ];
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        _ = ImageFrames.Decode(Encode(frames, size, 0, token), 1, output, token);
        await Assert.That(output.AsSpan().SequenceEqual(Pack([White, White, White, White, Blue, 0]))).IsTrue();
    }

    /// <summary>Compares the opaque and translucent canvas paths for the same half-white source.</summary>
    /// <param name="token">Cancels the operation.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_HalfWhite_WeightsBothStraightAlphaInputs(CancellationToken token)
    {
        const int Width = 2;
        const uint QuarterBlack = 0x40000000;
        const uint HalfWhite = 0x80FFFFFF;
        const uint OpaqueBlend = 0xFFBCBCBC;
        const uint TranslucentBlend = 0xA0E7E7E7;
        var size = new ImageSize(Width, 1);
        WebpAnimationFrame[] frames =
        [
            new(Pack([Black, QuarterBlack]), size, default),
            new(Pack([HalfWhite, HalfWhite]), size, 0, 0, default, true, false),
        ];
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        _ = ImageFrames.Decode(Encode(frames, size, 0, token), 1, output, token);
        await Assert.That(output.AsSpan().SequenceEqual(Pack([OpaqueBlend, TranslucentBlend]))).IsTrue();
    }

    /// <summary>Round-trips independently generated full replacement frames with hidden RGB and alpha.</summary>
    /// <param name="token">Cancels generated cases.</param>
    /// <returns>The generated check.</returns>
    [Test]
    public Task Encode_GeneratedReplacementFrames_RoundTripLosslessly(CancellationToken token)
    {
        const int Cases = 96;
        const int Small = 9;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, Small], Gen.Int[1, Small], static (width, height) => new ImageSize(width, height));
        var input = sizes.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount << 1].Select(bytes => new Input(size, bytes)));
        return input.SampleAsync(item => VerifyAsync(item, token), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Rejects a writer rectangle whose origin does not fit the two-pixel coordinate grid.</summary>
    /// <param name="token">Cancels the operation.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Encode_OddOrigin_DoesNotWrite(CancellationToken token)
    {
        const int Width = 2;
        var frame = new WebpAnimationFrame(Pack([White]), new(1, 1), 1, 0, default, false, false);
        await using var output = new MemoryStream();
        await Assert.That(() => WebpAnimationEncoder.Encode([frame], new(Width, 1), 0, 0, output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.Length).IsEqualTo(0);
    }

    /// <summary>Rejects an out-of-bounds frame descriptor and a truncated RIFF extent.</summary>
    /// <param name="truncate">Whether to truncate the file instead of corrupting its X field.</param>
    /// <param name="token">Cancels the operation.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Count_DamagedAnimation_RejectsTheContainer(bool truncate, CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        var valid = Encode([new(Pack([White]), size, default)], size, 0, token);
        var broken = truncate ? valid[..^1] : valid;
        if (!truncate)
        {
            var offset = broken.AsSpan().IndexOf("ANMF"u8);
            broken[offset + WebpChunk.HeaderBytes] = 1;
        }

        await Assert.That(() => ImageFrames.GetCount(broken, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects truncated or reordered animation chunks without decompressing an image.</summary>
    /// <param name="position">The chunk whose header or declared payload changes.</param>
    /// <param name="length">A replacement length, or -1 to rename the chunk to ANIM.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(30, 0)]
    [Arguments(44, 0)]
    [Arguments(44, -1)]
    public async Task Count_InvalidControlOrFrameHeader_RejectsTheContainer(int position, int length, CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        var encoded = Encode([new(Pack([White]), size, default)], size, 0, token);
        if (length < 0)
        {
            "ANIM"u8.CopyTo(encoded.AsSpan(position));
        }
        else
        {
            BinaryPrimitives.WriteInt32LittleEndian(encoded.AsSpan(position + sizeof(uint)), length);
        }

        await Assert.That(() => ImageFrames.GetCount(encoded, token)).Throws<InvalidDataException>();
    }

    /// <summary>Checks the first-frame compatibility path, which composes over transparent black.</summary>
    /// <param name="fullCanvas">Whether the first frame can decode directly into the destination.</param>
    /// <param name="blend">Whether transparent hidden color is discarded.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task Decode_DefaultImage_PreservesTransparentCanvas(bool fullCanvas, bool blend, CancellationToken token)
    {
        const int Right = 2;
        const uint Hidden = 0x00ABCDEF;
        var size = new ImageSize(Right + 1, 1);
        var frame = fullCanvas
            ? new WebpAnimationFrame(Pack([White, Hidden, Blue]), size, 0, 0, default, blend, false)
            : new WebpAnimationFrame(Pack([Hidden]), new(1, 1), Right, 0, default, blend, false);
        var encoded = Encode([frame], size, Background, token);
        var decoded = new byte[size.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(encoded, decoded, token);
        var expected = fullCanvas ? Pack([White, 0, Blue]) : Pack([0, 0, blend ? 0 : Hidden]);
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks that frame metadata and replay reject an index past the final frame.</summary>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task FrameAccess_PastEnd_ThrowsBeforeTouchingCanvas(CancellationToken token)
    {
        var size = new ImageSize(1, 1);
        var encoded = Encode([new(Pack([White]), size, default)], size, 0, token);
        var output = Pack([Blue]);
        await Assert.That(() => ImageFrames.GetDelay(encoded, 1, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => ImageFrames.Decode(encoded, 1, output, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.AsSpan().SequenceEqual(Pack([Blue]))).IsTrue();
    }

    /// <summary>Supports still WebP through the same display-frame API.</summary>
    /// <param name="token">Cancels the operation.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task StillWebp_HasOneUntimedFrame(CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        var size = new ImageSize(1, 1);
        var source = Pack([White]);
        ImageEncoders.Encode("webp", source, size, writer, token);
        var destination = new byte[size.RedGreenBlueAlphaByteCount];
        _ = ImageFrames.Decode(writer.WrittenMemory, 0, destination, token);
        await Assert.That(ImageFrames.GetCount(writer.WrittenSpan, token)).IsEqualTo(1);
        await Assert.That(ImageFrames.GetDelay(writer.WrittenSpan, 0, token)).IsEqualTo(TimeSpan.Zero);
        await Assert.That(destination.AsSpan().SequenceEqual(source)).IsTrue();
    }

    /// <summary>Checks each generated full-canvas buffer against its exact source frame.</summary>
    /// <param name="input">Two packed frames stored back to back.</param>
    /// <param name="token">Cancels the operation.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task VerifyAsync(Input input, CancellationToken token)
    {
        var size = input.Size;
        var length = size.RedGreenBlueAlphaByteCount;
        var first = input.Pixels.AsMemory(0, length);
        var second = input.Pixels.AsMemory(length);
        var encoded = Encode([new(first, size, default), new(second, size, default)], size, 0, token);
        var decoded = new byte[length];
        _ = ImageFrames.Decode(encoded, 0, decoded, token);
        await Assert.That(decoded.AsSpan().SequenceEqual(first.Span)).IsTrue();
        _ = ImageFrames.Decode(encoded, 1, decoded, token);
        await Assert.That(decoded.AsSpan().SequenceEqual(second.Span)).IsTrue();
    }

    /// <summary>Encodes an animation for the test without touching the filesystem.</summary>
    /// <param name="frames">The frame rectangles.</param>
    /// <param name="size">The canvas dimensions.</param>
    /// <param name="background">The ARGB background.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The complete WebP file.</returns>
    private static byte[] Encode(ReadOnlySpan<WebpAnimationFrame> frames, ImageSize size, uint background, CancellationToken token)
    {
        using var output = new MemoryStream();
        WebpAnimationEncoder.Encode(frames, size, 0, background, output, token);
        return output.ToArray();
    }

    /// <summary>Packs sample RGBA words in little-endian byte order.</summary>
    /// <param name="words">The samples.</param>
    /// <returns>The packed pixels.</returns>
    private static byte[] Pack(ReadOnlySpan<uint> words)
    {
        var bytes = new byte[words.Length * sizeof(uint)];
        for (var index = 0; index < words.Length; index++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(index * sizeof(uint)), words[index]);
        }

        return bytes;
    }

    /// <summary>The dimensions and pixels of two generated frames.</summary>
    /// <param name="Size">The size of each frame.</param>
    /// <param name="Pixels">Both frames' packed RGBA data.</param>
    private readonly record struct Input(ImageSize Size, byte[] Pixels);
}
