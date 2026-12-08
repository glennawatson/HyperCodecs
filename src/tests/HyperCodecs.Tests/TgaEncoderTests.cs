// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Tga;

namespace HyperCodecs.Tests;

/// <summary>Checks exact TGA 2.0 output and generated RGBA roundtrips.</summary>
public sealed class TgaEncoderTests
{
    /// <summary>The number of bytes in a TGA 2.0 Extension Area.</summary>
    private const int ExtensionLength = 495;

    /// <summary>The number of bytes in a TGA File Footer.</summary>
    private const int FooterLength = 26;

    /// <summary>The byte count before the encoded raster begins.</summary>
    private const int HeaderLength = 18;

    /// <summary>Checks the origin, swizzle, alpha and footer against the on-wire format.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_TwoStraightAlphaRows_WritesExactTga20(CancellationToken cancellationToken)
    {
        const int Width = 5;
        const int Height = 2;
        const int ExtensionOffset = 58;
        const int VersionLetterOffset = 469;
        const byte ExtensionSizeLowByte = 0xEF;
        const byte StraightAlpha = 3;
        const string ExpectedImage = "000002000000000000000000050002002028030201040D0C0B0E1716151821201F222B2A292C0302FD000E0D0C7F181716FF222120802C2B2A2D";
        const string ExpectedFooter = "3A0000000000000054525545564953494F4E2D5846494C452E00";
        var pixels = Convert.FromHexString("010203040B0C0D0E151617181F202122292A2B2CFD0203000C0D0E7F161718FF202122802A2B2C2D");
        var output = new ArrayBufferWriter<byte>();
        TgaEncoder.Encode(pixels, new(Width, Height), output, cancellationToken);
        var encoded = output.WrittenMemory;
        var expectedExtension = new byte[ExtensionLength];
        expectedExtension[0] = ExtensionSizeLowByte;
        expectedExtension[1] = 1;
        expectedExtension[VersionLetterOffset] = (byte)' ';
        expectedExtension[^1] = StraightAlpha;

        await Assert.That(encoded.Length).IsEqualTo(ExtensionOffset + ExtensionLength + FooterLength);
        await Assert.That(Convert.ToHexString(encoded.Span[..ExtensionOffset])).IsEqualTo(ExpectedImage);
        await Assert.That(encoded.Span.Slice(ExtensionOffset, ExtensionLength).SequenceEqual(expectedExtension)).IsTrue();
        await Assert.That(Convert.ToHexString(encoded.Span[^FooterLength..])).IsEqualTo(ExpectedFooter);
    }

    /// <summary>Checks packet flags, counts, full-alpha comparisons and the compressed footer offset.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeRunLength_MixedPixels_WritesExactTypeTenPackets(CancellationToken cancellationToken)
    {
        const int Width = 9;
        const int ExtensionOffset = 46;
        const string Input = "01020300010203800A0B0C0D0A0B0C0D131415161F202122292A2B2C292A2B2C292A2B2C";
        const string ExpectedImage = "00000A000000000000000000090001002028010302010003020180810C0B0A0D011514131621201F22822B2A292C";
        const string ExpectedFooter = "2E0000000000000054525545564953494F4E2D5846494C452E00";
        var output = new ArrayBufferWriter<byte>();
        TgaEncoder.EncodeRunLength(Convert.FromHexString(Input), new(Width, 1), output, cancellationToken);
        var encoded = output.WrittenMemory;

        await Assert.That(encoded.Length).IsEqualTo(ExtensionOffset + ExtensionLength + FooterLength);
        await Assert.That(Convert.ToHexString(encoded.Span[..ExtensionOffset])).IsEqualTo(ExpectedImage);
        await Assert.That(Convert.ToHexString(encoded.Span[^FooterLength..])).IsEqualTo(ExpectedFooter);
    }

    /// <summary>Checks that a repeat ends at the packet limit and again at the end of each scanline.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeRunLength_ConstantRows_SplitsAt128PixelsAndEachRow(CancellationToken cancellationToken)
    {
        const int Width = 130;
        const int Height = 2;
        const int EncodedRasterLength = 20;
        const string ExpectedPackets = "FF030201808103020180FF030201808103020180";
        var size = new ImageSize(Width, Height);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var sample = Convert.FromHexString("01020380");
        for (var index = 0; index < pixels.Length; index += ImageSize.PixelBytes)
        {
            sample.AsSpan().CopyTo(pixels.AsSpan(index));
        }

        var output = new ArrayBufferWriter<byte>();
        TgaEncoder.EncodeRunLength(pixels, size, output, cancellationToken);

        await Assert.That(Convert.ToHexString(output.WrittenSpan.Slice(HeaderLength, EncodedRasterLength))).IsEqualTo(ExpectedPackets);
        await Assert.That(output.WrittenCount).IsEqualTo(HeaderLength + EncodedRasterLength + ExtensionLength + FooterLength);
    }

    /// <summary>Checks that a raw packet stops at its seven-bit count limit.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodeRunLength_DistinctPixels_SplitsRawPacketAt128Pixels(CancellationToken cancellationToken)
    {
        const int RawLimit = 128;
        const byte FirstHeader = 0x7F;
        const int NextPacketOffset = HeaderLength + 1 + (RawLimit * ImageSize.PixelBytes);
        var size = new ImageSize(RawLimit + 1, 1);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        for (var column = 0; column < size.Width; column++)
        {
            pixels[column * ImageSize.PixelBytes] = (byte)column;
        }

        var output = new ArrayBufferWriter<byte>();
        TgaEncoder.EncodeRunLength(pixels, size, output, cancellationToken);

        await Assert.That(output.WrittenSpan[HeaderLength]).IsEqualTo(FirstHeader);
        await Assert.That(output.WrittenSpan[NextPacketOffset]).IsEqualTo((byte)0);
        await Assert.That(output.WrittenCount).IsEqualTo(NextPacketOffset + 1 + ImageSize.PixelBytes + ExtensionLength + FooterLength);
    }

    /// <summary>Checks generated dimensions and all four channels, even RGB under zero alpha.</summary>
    /// <param name="runLength">Whether to write run-length packets.</param>
    /// <param name="cancellationToken">Cancels sampling and codec operations.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Encode_GeneratedRedGreenBlueAlpha_RoundtripsExactly(bool runLength, CancellationToken cancellationToken)
    {
        const int SampleCount = 128;
        const int MaximumWidth = 257;
        const int MaximumHeight = 17;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var rasters = sizes.SelectMany(static size => Gen.Select(
            Gen.Byte.Array[size.RedGreenBlueAlphaByteCount],
            Gen.Bool,
            (pixels, repeat) => CreateRaster(size, pixels, repeat)));
        await rasters.SampleAsync(raster => AssertRoundtripAsync(raster, runLength, cancellationToken), seed: Seed, iter: SampleCount, threads: 1);
    }

    /// <summary>Checks that the writer rejects values that cannot fit in a TGA dimension field.</summary>
    /// <param name="oversizedWidth">Whether the width, rather than the height, exceeds the limit.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task Encode_DimensionExceedsWord_LeavesDestinationUnchanged(bool oversizedWidth, CancellationToken cancellationToken)
    {
        const int Oversized = ushort.MaxValue + 1;
        var size = oversizedWidth ? new ImageSize(Oversized, 1) : new ImageSize(1, Oversized);
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var output = new ArrayBufferWriter<byte>();
        await Assert.That(() => TgaEncoder.Encode(pixels, size, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks that a cancelled call leaves the destination untouched.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesDestinationUnchanged()
    {
        var token = new CancellationToken(canceled: true);
        var output = new ArrayBufferWriter<byte>();
        var pixels = new byte[ImageSize.PixelBytes];
        await Assert.That(() => TgaEncoder.Encode(pixels, new(1, 1), output, token)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Creates arbitrary or repeat-heavy pixels for the roundtrip property.</summary>
    /// <param name="size">The dimensions of the raster.</param>
    /// <param name="pixels">The generated byte samples.</param>
    /// <param name="repeat">Whether some pixels should repeat the preceding value.</param>
    /// <returns>A packed RGBA raster of the specified dimensions.</returns>
    private static Raster CreateRaster(ImageSize size, byte[] pixels, bool repeat)
    {
        if (!repeat)
        {
            return new(size, pixels);
        }

        var sequence = pixels.ToArray();
        for (var index = ImageSize.PixelBytes; index < sequence.Length; index += ImageSize.PixelBytes)
        {
            if ((pixels[index] & 1) == 0)
            {
                sequence.AsSpan(index - ImageSize.PixelBytes, ImageSize.PixelBytes).CopyTo(sequence.AsSpan(index));
            }
        }

        return new(size, sequence);
    }

    /// <summary>Compares the decoded image with the original generated RGBA raster.</summary>
    /// <param name="raster">The source dimensions and pixels.</param>
    /// <param name="runLength">Whether to write run-length packets.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundtripAsync(Raster raster, bool runLength, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        if (runLength)
        {
            TgaEncoder.EncodeRunLength(raster.Pixels, raster.Size, output, cancellationToken);
        }
        else
        {
            TgaEncoder.Encode(raster.Pixels, raster.Size, output, cancellationToken);
        }

        var pixels = new byte[raster.Pixels.Length];
        var size = TgaImage.Decode(output.WrittenSpan, pixels, cancellationToken);
        await Assert.That(size).IsEqualTo(raster.Size);
        await Assert.That(pixels.AsSpan().SequenceEqual(raster.Pixels)).IsTrue();
    }

    /// <summary>A generated raster with packed RGBA8 pixels.</summary>
    /// <param name="Size">The raster dimensions.</param>
    /// <param name="Pixels">The raster's straight-alpha pixels.</param>
    private sealed record Raster(ImageSize Size, byte[] Pixels);
}
