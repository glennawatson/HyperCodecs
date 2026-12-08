// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

#if ANDROID
using System.Buffers;
using System.Runtime.InteropServices;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Platform;
using HyperCodecs.Platform.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the system codec against generated RGBA8 images on Android devices.</summary>
public sealed class AndroidSystemImageCodecsTests
{
    /// <summary>The first Android API level exposing the native image codec.</summary>
    private const int NativeApiLevel = 30;

    /// <summary>The number of mutation cases.</summary>
    private const int Samples = 96;

    /// <summary>The largest frame the corruption test will allocate.</summary>
    private const int FuzzPixelLimit = 128 * 128;

    /// <summary>The RGBA row stride multiplier.</summary>
    private const int PixelBytes = sizeof(uint);

    /// <summary>The marker left outside the writable raster.</summary>
    private const byte Guard = 0xD3;

    /// <summary>The number of distinct colour samples in each synthetic row.</summary>
    private const int SampleWidth = 3;

    /// <summary>The number of synthetic rows, sufficient to detect vertical reversal.</summary>
    private const int SampleHeight = 2;

    /// <summary>Three unequal colour samples per row and two rows for orientation checks.</summary>
    private static readonly ImageSize SampleSize = new(SampleWidth, SampleHeight);

    /// <summary>Gets a single straight-alpha colour for the lossy encoder check.</summary>
    private static ReadOnlySpan<byte> JpegColour => [0xDC, 0x97, 0x2C, 0x69];

    /// <summary>Gets the source raster, including hidden and partially transparent colour samples.</summary>
    private static ReadOnlySpan<byte> Pixels =>
    [
        0x12, 0x35, 0xA1, 0x00,
        0x54, 0x18, 0x72, 0x41,
        0x95, 0xA3, 0x43, 0xFF,
        0xD5, 0x67, 0x10, 0xAA,
        0xF0, 0x82, 0x76, 0x30,
        0x8D, 0x81, 0xBC, 0xFF,
    ];

    /// <summary>Checks the size and field order of the five native bitmap words.</summary>
    /// <returns>A task that completes after checking the binary layout.</returns>
    [Test]
    public async Task BitmapInfo_MatchesTheNativeWordLayout()
    {
        Span<AndroidBitmapInfo> layout = stackalloc AndroidBitmapInfo[1];
        layout[0] = new(0x11U, 0x22U, 0x33U, -1, 0x55U);
        var words = MemoryMarshal.Cast<AndroidBitmapInfo, uint>(layout);
        await Assert.That(words.SequenceEqual([0x11U, 0x22U, 0x33U, uint.MaxValue, 0x55U])).IsTrue();
    }

    /// <summary>Checks native decode against a managed PNG, and native encode against the managed decoder.</summary>
    /// <param name="cancellationToken">Cancels the two codec comparisons.</param>
    /// <returns>A task that completes after both comparisons pass.</returns>
    [Test]
    public async Task Png_PreservesPixelsAcrossIndependentPaths(CancellationToken cancellationToken)
    {
        LimitToSupportedDevice();
        var managed = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(ImageFileFormat.Png, Pixels, SampleSize, managed, cancellationToken);
        var decoded = new byte[SampleSize.RedGreenBlueAlphaByteCount];
        var gotSize = SystemImageCodecs.TryGetSize(managed.WrittenSpan, out var size, out _, cancellationToken);
        var gotPixels = SystemImageCodecs.TryDecode(managed.WrittenSpan, decoded, out var decodedSize, out _, cancellationToken);
        await Assert.That(gotSize).IsTrue();
        await Assert.That(gotPixels).IsTrue();
        await Assert.That(size).IsEqualTo(SampleSize);
        await Assert.That(decodedSize).IsEqualTo(SampleSize);
        await Assert.That(decoded.AsSpan().SequenceEqual(Pixels)).IsTrue();

        var native = new ArrayBufferWriter<byte>();
        var encoded = SystemImageCodecs.TryEncode(ImageFileFormat.Png, Pixels, SampleSize, native, out _, cancellationToken);
        await Assert.That(encoded).IsTrue();
        var image = ImageDecoders.Load(native.WrittenMemory, cancellationToken);
        await Assert.That(image.Pixels.Span.SequenceEqual(Pixels)).IsTrue();
    }

    /// <summary>Checks the system JPEG writer's channel order and alpha removal using the managed decoder.</summary>
    /// <param name="cancellationToken">Cancels system encoding and managed decoding.</param>
    /// <returns>A task that completes when the decoded solid colour and dimensions agree.</returns>
    [Test]
    public async Task Jpeg_PreservesSolidRgbAndProducesOpaquePixels(CancellationToken cancellationToken)
    {
        const int Side = 8;
        const int Tolerance = 4;
        LimitToSupportedDevice();
        var size = new ImageSize(Side, Side);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < pixels.Length; offset += PixelBytes)
        {
            JpegColour.CopyTo(pixels.AsSpan(offset));
        }

        var encoded = new ArrayBufferWriter<byte>();
        await Assert.That(SystemImageCodecs.TryEncode(ImageFileFormat.Jpeg, pixels, size, encoded, out _, cancellationToken)).IsTrue();
        var image = ImageDecoders.Load(encoded.WrittenMemory, cancellationToken);
        await Assert.That(image.Size).IsEqualTo(size);
        var colour = JpegColour;
        var decoded = image.Pixels.Span;
        var close = true;
        for (var offset = 0; offset < decoded.Length; offset += PixelBytes)
        {
            for (var channel = 0; channel < PixelBytes - 1; channel++)
            {
                close &= Math.Abs(decoded[offset + channel] - colour[channel]) <= Tolerance;
            }

            close &= decoded[offset + PixelBytes - 1] == byte.MaxValue;
        }

        await Assert.That(close).IsTrue();
    }

    /// <summary>Checks that declining an unsupported output format does not advance the writer.</summary>
    /// <param name="cancellationToken">Cancels the format check.</param>
    /// <returns>A task that completes after checking the existing output.</returns>
    [Test]
    public async Task TryEncode_UnsupportedFormatLeavesWriterUntouched(CancellationToken cancellationToken)
    {
        LimitToSupportedDevice();
        var destination = new ArrayBufferWriter<byte>();
        destination.Write("existing"u8);
        var encoded = SystemImageCodecs.TryEncode(ImageFileFormat.Pam, Pixels, SampleSize, destination, out var reason, cancellationToken);
        await Assert.That(encoded).IsFalse();
        await Assert.That(string.IsNullOrEmpty(reason)).IsFalse();
        await Assert.That(destination.WrittenSpan.SequenceEqual("existing"u8)).IsTrue();
    }

    /// <summary>Checks short output and truncation without letting native code write past the raster.</summary>
    /// <param name="cancellationToken">Cancels input preparation and fuzzing.</param>
    /// <returns>A task that completes after checking the short destination and mutated images.</returns>
    [Test]
    public async Task TryDecode_CorruptionCannotOverwriteTail(CancellationToken cancellationToken)
    {
        LimitToSupportedDevice();
        var input = new ArrayBufferWriter<byte>();
        ImageEncoders.Encode(ImageFileFormat.Png, Pixels, SampleSize, input, cancellationToken);
        await Assert.That(() => SystemImageCodecs.TryDecode(input.WrittenSpan, [], out _, out _, cancellationToken))
            .Throws<ArgumentOutOfRangeException>();

        var inputs = Gen.Select(
            Gen.Int[0, input.WrittenCount - 1],
            Gen.Byte,
            Gen.Bool,
            (offset, value, truncate) => Mutate(input.WrittenSpan, offset, value, truncate));
        inputs.Sample(image => PreservesTail(image, cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Mutates one encoded byte or truncates the image before that byte.</summary>
    /// <param name="input">The generated PNG bytes.</param>
    /// <param name="offset">The generated image offset.</param>
    /// <param name="value">The generated mutation mask.</param>
    /// <param name="truncate">Whether to truncate rather than mutate.</param>
    /// <returns>The fuzz case with its own storage.</returns>
    private static byte[] Mutate(ReadOnlySpan<byte> input, int offset, byte value, bool truncate)
    {
        if (truncate)
        {
            return input[..offset].ToArray();
        }

        var mutated = input.ToArray();
        mutated[offset] ^= value;
        return mutated;
    }

    /// <summary>Detects writes beyond the frame bytes requested by a recognized input.</summary>
    /// <param name="image">A mutated PNG.</param>
    /// <param name="cancellationToken">Cancels native inspection and decoding.</param>
    /// <returns>Whether the sentinel and reported dimensions are consistent.</returns>
    private static bool PreservesTail(byte[] image, CancellationToken cancellationToken)
    {
        if (!SystemImageCodecs.TryGetSize(image, out var size, out var reason, cancellationToken))
        {
            return !string.IsNullOrEmpty(reason);
        }

        if (size.RedGreenBlueAlphaByteCount > FuzzPixelLimit * PixelBytes)
        {
            return true;
        }

        var pixels = new byte[size.RedGreenBlueAlphaByteCount + 1];
        pixels[^1] = Guard;
        var decoded = SystemImageCodecs.TryDecode(image, pixels, out var decodedSize, out reason, cancellationToken);
        return pixels[^1] == Guard && (decoded ? decodedSize == size : !string.IsNullOrEmpty(reason));
    }

    /// <summary>Skips only devices that cannot expose the public Android image API.</summary>
    private static void LimitToSupportedDevice()
    {
        if (!OperatingSystem.IsAndroidVersionAtLeast(NativeApiLevel))
        {
            Skip.Test("Android system imaging requires API level 30.");
        }
    }
}
#endif
