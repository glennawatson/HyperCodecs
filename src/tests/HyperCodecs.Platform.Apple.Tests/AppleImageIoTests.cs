// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if MACOS || IOS || TVOS || MACCATALYST
using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Platform.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks native image decoding and encoding on the macOS target.</summary>
public sealed class AppleImageIoTests
{
    /// <summary>The number of distinct rows in the test raster.</summary>
    private const int SampleHeight = 2;

    /// <summary>The number of columns in the test raster.</summary>
    private const int SampleWidth = 1;

    /// <summary>The bytes of one red, green, blue and alpha pixel.</summary>
    private const int RedGreenBlueAlphaBytes = 4;

    /// <summary>The bytes of the test raster, kept constant so the guarded decode output can live on the stack.</summary>
    private const int SampleByteCount = SampleWidth * SampleHeight * RedGreenBlueAlphaBytes;

    /// <summary>The width and height of an asymmetric two-row raster.</summary>
    private static readonly ImageSize SampleSize = new(SampleWidth, SampleHeight);

    /// <summary>Gets an opaque red pixel over an opaque blue pixel.</summary>
    private static ReadOnlySpan<byte> OpaquePixels => [0xFF, 0x00, 0x00, 0xFF, 0x00, 0x00, 0xFF, 0xFF];

    /// <summary>Checks that native PNG preserves row order across the managed and native decoders.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task that completes when both decoders return the expected raster.</returns>
    [Test]
    public async Task TryDecode_OpaquePng_PreservesRowOrder(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(PlatformImageCodecs.TryEncode(ImageFileFormat.Png, OpaquePixels, SampleSize, output, out var encodeReason, cancellationToken))
            .IsTrue().Because(encodeReason ?? "An opaque sRGB raster can be encoded.");
        var nativePixels = new byte[SampleSize.RedGreenBlueAlphaByteCount];
        var managedPixels = new byte[nativePixels.Length];
        await Assert.That(PlatformImageCodecs.TryGetSize(output.WrittenSpan, out var openSize, out var openReason, cancellationToken))
            .IsTrue().Because(openReason ?? "The encoded PNG has a readable header.");
        await Assert.That(openSize).IsEqualTo(SampleSize);
        await Assert.That(PlatformImageCodecs.TryDecode(output.WrittenSpan, nativePixels, out var nativeSize, out var decodeReason, cancellationToken))
            .IsTrue().Because(decodeReason ?? "The native decoder supports opaque PNG.");
        var managedSize = ImageDecoders.Decode(output.WrittenMemory, managedPixels, cancellationToken);
        await Assert.That(nativeSize).IsEqualTo(SampleSize);
        await Assert.That(managedSize).IsEqualTo(SampleSize);
        await Assert.That(nativePixels.AsSpan().SequenceEqual(OpaquePixels)).IsTrue();
        await Assert.That(managedPixels.AsSpan().SequenceEqual(OpaquePixels)).IsTrue();
    }

    /// <summary>Verifies that the optional encoder does not silently drop hidden RGB from lossless output.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task that completes when fallback is requested and nothing has been appended.</returns>
    [Test]
    public async Task TryEncode_TransparentPng_LeavesWriterUnchanged(CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        output.Write("marker"u8);
        var written = PlatformImageCodecs.TryEncode(ImageFileFormat.Png, [0x7A, 0x2B, 0xDB, 0], new(1, 1), output, out var reason, cancellationToken);
        await Assert.That(written).IsFalse();
        await Assert.That(reason).IsNotNull();
        await Assert.That(output.WrittenSpan.SequenceEqual("marker"u8)).IsTrue();
    }

    /// <summary>Checks bounded prefixes of a synthetic PNG without relying on installed media.</summary>
    /// <param name="cancellationToken">Cancels encoding and generated cases.</param>
    /// <returns>A task that completes when the prefix cases preserve the output bounds.</returns>
    [Test]
    public async Task TryDecode_TruncatedPng_KeepsTheOutputGuard(CancellationToken cancellationToken)
    {
        var encoder = new ArrayBufferWriter<byte>();
        await Assert.That(PlatformImageCodecs.TryEncode(ImageFileFormat.Png, OpaquePixels, SampleSize, encoder, out var reason, cancellationToken))
            .IsTrue().Because(reason ?? "An opaque sRGB raster can be encoded.");
        var source = encoder.WrittenSpan.ToArray();
        const int Samples = 64;
        Gen.Int[0, source.Length - 1].Sample(
            length => HasGuard(source.AsSpan(0, length), cancellationToken),
            iter: Samples,
            threads: 1);
    }

    /// <summary>Checks that the native decoder respects the output slice, including after a partial decode.</summary>
    /// <param name="source">The bounded PNG prefix.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>Whether the guard byte remains unchanged and any reported dimensions are correct.</returns>
    private static bool HasGuard(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        const byte Guard = 0xA5;
        Span<byte> output = stackalloc byte[SampleByteCount + 1];
        output[^1] = Guard;
        var decoded = PlatformImageCodecs.TryDecode(source, output[..^1], out var size, out _, cancellationToken);
        return output[^1] == Guard && (!decoded || size == SampleSize);
    }
}
#endif
