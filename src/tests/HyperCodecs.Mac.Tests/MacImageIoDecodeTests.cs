// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Platform.Images;

namespace HyperCodecs.Mac.Tests;

/// <summary>Checks the pixels Image I/O reads and writes for each kind of file.</summary>
public sealed class MacImageIoDecodeTests
{
    /// <summary>An odd width, which gives a row Core Graphics may pad.</summary>
    private const int Width = 5;

    /// <summary>The height of the test pictures.</summary>
    private const int Height = 3;

    /// <summary>The bytes of the test picture.</summary>
    private const int Bytes = Width * Height * sizeof(uint);

    /// <summary>The last pixel, which the opacity scan reaches after its four pixel steps.</summary>
    private const int LastPixel = (Width * Height) - 1;

    /// <summary>Where a pixel holds its alpha.</summary>
    private const int Alpha = 3;

    /// <summary>The pixels across the gray test picture.</summary>
    private const int GrayWidth = 2;

    /// <summary>What a file cut in half is divided by.</summary>
    private const int Half = 2;

    /// <summary>Gets two gray pixels, each a gray sample and its alpha.</summary>
    private static byte[] GraySamples => [byte.MaxValue, 1, 1, byte.MaxValue];

    /// <summary>A PNG with straight alpha reads back sample for sample, hidden color included.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryDecode_TransparentPng_KeepsTheStraightSamples()
    {
        var pixels = Pattern();
        var file = PngSamples.Write(pixels, Width, Height, PngSamples.RedGreenBlueAlpha);
        var read = new byte[Bytes];

        var decoded = PlatformImageCodecs.TryDecode(file, read, out var size, out var reason, CancellationToken.None);

        await Assert.That(decoded).IsTrue().Because(reason ?? "Straight RGBA8 is copied as stored.");
        await Assert.That(size).IsEqualTo(new(Width, Height));
        await Assert.That(read.AsSpan().SequenceEqual(pixels)).IsTrue();
    }

    /// <summary>A gray PNG with alpha is not straight RGBA8, so it is refused with a reason.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryDecode_GrayAlphaPng_IsRefused()
    {
        var file = PngSamples.Write(GraySamples, GrayWidth, 1, PngSamples.GrayAlpha);
        var read = new byte[GrayWidth * sizeof(uint)];

        var decoded = PlatformImageCodecs.TryDecode(file, read, out var size, out var reason, CancellationToken.None);

        await Assert.That(decoded).IsFalse();
        await Assert.That(reason).IsNotNull();
        await Assert.That(size).IsEqualTo(default(ImageSize));
    }

    /// <summary>A file cut short never claims a picture it could not read, and a file cut in half gives a reason.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryDecode_CutShort_GivesAReason()
    {
        var file = PngSamples.Write(Pattern(), Width, Height, PngSamples.RedGreenBlueAlpha);
        var read = new byte[Bytes];
        var withoutReason = 0;
        for (var length = 0; length < file.Length; length++)
        {
            var decoded = PlatformImageCodecs.TryDecode(file.AsSpan(0, length), read, out _, out var reason, CancellationToken.None);
            withoutReason += !decoded && reason is null ? 1 : 0;
        }

        await Assert.That(withoutReason).IsEqualTo(0);
        await Assert.That(PlatformImageCodecs.TryDecode(file.AsSpan(0, file.Length / Half), read, out _, out _, CancellationToken.None)).IsFalse();
    }

    /// <summary>Bytes that are no picture give a reason from both readers.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NotAPicture_GivesAReason()
    {
        byte[] file = [1, 2, 3, 4, 5, 6, 7, 8];

        await Assert.That(PlatformImageCodecs.TryGetSize(file, out _, out var sizeReason, CancellationToken.None)).IsFalse();
        await Assert.That(PlatformImageCodecs.TryDecode(file, new byte[Bytes], out _, out var decodeReason, CancellationToken.None)).IsFalse();
        await Assert.That(sizeReason).IsNotNull();
        await Assert.That(decodeReason).IsNotNull();
    }

    /// <summary>Each format the system writes reads back at its own size.</summary>
    /// <param name="format">The format.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(ImageFileFormat.Bmp)]
    [Arguments(ImageFileFormat.Jpeg)]
    [Arguments(ImageFileFormat.Png)]
    [Arguments(ImageFileFormat.Tiff)]
    public async Task TryEncode_Opaque_ReadsBack(ImageFileFormat format)
    {
        var pixels = Pattern();
        for (var alpha = Alpha; alpha < pixels.Length; alpha += sizeof(uint))
        {
            pixels[alpha] = byte.MaxValue;
        }

        var writer = new ArrayBufferWriter<byte>();

        var encoded = PlatformImageCodecs.TryEncode(format, pixels, new(Width, Height), writer, out var reason, CancellationToken.None);
        await Assert.That(encoded).IsTrue().Because(reason ?? "An opaque raster can be written.");
        var decoded = PlatformImageCodecs.TryDecode(writer.WrittenSpan, new byte[Bytes], out var size, out var decodeReason, CancellationToken.None);

        await Assert.That(decoded).IsTrue().Because(decodeReason ?? "The system reads what it writes.");
        await Assert.That(size).IsEqualTo(new(Width, Height));
    }

    /// <summary>A lossless format refuses transparency wherever it is, and writes nothing.</summary>
    /// <param name="transparentPixel">The pixel made transparent.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(LastPixel)]
    public async Task TryEncode_TransparentPixel_IsRefused(int transparentPixel)
    {
        var pixels = new byte[Bytes];
        Array.Fill(pixels, byte.MaxValue);
        pixels[(transparentPixel * sizeof(uint)) + Alpha] = 0;
        var writer = new ArrayBufferWriter<byte>();

        var encoded = PlatformImageCodecs.TryEncode(ImageFileFormat.Png, pixels, new(Width, Height), writer, out var reason, CancellationToken.None);

        await Assert.That(encoded).IsFalse();
        await Assert.That(reason).IsNotNull();
        await Assert.That(writer.WrittenCount).IsEqualTo(0);
    }

    /// <summary>JPEG drops alpha by design, so it takes a transparent picture.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryEncode_TransparentJpeg_IsWritten()
    {
        var writer = new ArrayBufferWriter<byte>();

        var encoded = PlatformImageCodecs.TryEncode(ImageFileFormat.Jpeg, Pattern(), new(Width, Height), writer, out _, CancellationToken.None);

        await Assert.That(encoded).IsTrue();
        await Assert.That(writer.WrittenCount).IsGreaterThan(0);
    }

    /// <summary>Makes pixels that differ from each other and are not opaque.</summary>
    /// <returns>The pixels.</returns>
    private static byte[] Pattern()
    {
        const int Step = 7;
        var pixels = new byte[Bytes];
        for (var index = 0; index < pixels.Length; index++)
        {
            pixels[index] = unchecked((byte)((index + 1) * Step));
        }

        return pixels;
    }
}
