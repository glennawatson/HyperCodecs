// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Xbm;

namespace HyperCodecs.Tests;

/// <summary>Checks X11 bitmap declarations, padding, hotspot options and generated raster encoding.</summary>
public sealed class XbmEncoderTests
{
    /// <summary>The symbol name used in the packed bitmap tests.</summary>
    private const string PointerName = "pointer";

    /// <summary>Checks the declaration syntax, low-bit-first layout and zeroed row padding.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePacked_NonAlignedRows_WritesExactX11Bitmap(CancellationToken cancellationToken)
    {
        const int Width = 9;
        const int Height = 2;
        var expected = "#define pointer_width 9\n#define pointer_height 2\n#define pointer_x_hot 8\nstatic unsigned char pointer_bits[] = {\n  0x81, 0x01,\n  0x02, 0x00,\n};\n"u8;
        var output = new ArrayBufferWriter<byte>();
        XbmEncoder.EncodePacked([0x81, 0xFF, 0x02, 0xFE], new(Width, Height), new(PointerName, Width - 1, -1), output, cancellationToken);

        await Assert.That(output.WrittenSpan.SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the exact cutoff and ignores alpha when assigning black or white.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_ColorsOnEitherSideOfThreshold_WritesOpaqueBlackAndWhite(CancellationToken cancellationToken)
    {
        const int Width = 9;
        ReadOnlySpan<byte> source =
        [
            0x7F, 0x80, 0x80, 0x00, 0x80, 0x80, 0x80, 0xFF,
            0x00, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0x00,
            0x80, 0x7F, 0x80, 0xFF, 0x80, 0x80, 0x80, 0x00,
            0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
            0x80, 0x80, 0x7F, 0xFF,
        ];
        ReadOnlySpan<byte> expected =
        [
            0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
            0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
            0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
            0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF,
            0x00, 0x00, 0x00, 0xFF,
        ];
        var destination = new ArrayBufferWriter<byte>();
        XbmEncoder.Encode(source, new(Width, 1), destination, cancellationToken);

        var header = "#define bitmap_width 9\n#define bitmap_height 1\nstatic unsigned char bitmap_bits[] = {\n"u8;
        var pixels = new byte[source.Length];
        var information = XbmImages.Decode(destination.WrittenSpan, pixels, cancellationToken);
        var equal = pixels.AsSpan().SequenceEqual(expected);
        await Assert.That(destination.WrittenSpan.StartsWith(header)).IsTrue();
        await Assert.That(information).IsEqualTo(new(new(Width, 1), -1, -1));
        await Assert.That(equal).IsTrue();
    }

    /// <summary>Checks that a long custom name is preserved in all declarations.</summary>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePacked_LongSymbol_PreservesNameAndBothHotspots(CancellationToken cancellationToken)
    {
        const int NameLength = 129;
        var destination = new ArrayBufferWriter<byte>();
        XbmEncoder.EncodePacked([1], new(1, 1), new(new('x', NameLength), 0, 0), destination, cancellationToken);

        var information = XbmImages.GetInformation(destination.WrittenSpan, cancellationToken);
        var names = CountLongSymbols(destination.WrittenSpan, NameLength);
        const int Declarations = 5;
        await Assert.That(names).IsEqualTo(Declarations);
        await Assert.That(information).IsEqualTo(new(new(1, 1), 0, 0));
    }

    /// <summary>Checks generated sizes, channel values, row padding and hotspot coordinates.</summary>
    /// <param name="cancellationToken">Cancels sampling and codec operations.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedRedGreenBlueAlphaAndPackedInputs_RoundtripMatchesReference(CancellationToken cancellationToken)
    {
        const int Samples = 128;
        const int MaximumWidth = 137;
        const int MaximumHeight = 17;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var rasters = sizes.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Raster(size, pixels)));
        await rasters.SampleAsync(raster => AssertRoundtripAsync(raster, cancellationToken), seed: Seed, iter: Samples, threads: 1);
    }

    /// <summary>Rejects names that could emit anything other than one C identifier.</summary>
    /// <param name="name">The invalid name.</param>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("9pointer")]
    [Arguments("pointer-name")]
    [Arguments("pointer\n#undef")]
    [Arguments("pöinter")]
    public async Task EncodePacked_InvalidSymbol_LeavesDestinationUnchanged(string name, CancellationToken cancellationToken)
    {
        var destination = new ArrayBufferWriter<byte>();
        await Assert.That(() => XbmEncoder.EncodePacked([0], new(1, 1), new(name, -1, -1), destination, cancellationToken)).Throws<ArgumentException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Rejects hotspots outside the raster and a raster with a missing source byte.</summary>
    /// <param name="cancellationToken">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePacked_InvalidHotspotOrLength_LeavesDestinationUnchanged(CancellationToken cancellationToken)
    {
        const int Width = 9;
        var destination = new ArrayBufferWriter<byte>();
        await Assert.That(() => XbmEncoder.EncodePacked([0, 0], new(Width, 1), new(PointerName, Width, -1), destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => XbmEncoder.EncodePacked([0], new(Width, 1), new(PointerName, -1, -1), destination, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Checks cancellation before the first declaration is written.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePacked_PreCancelled_LeavesDestinationUnchanged()
    {
        var destination = new ArrayBufferWriter<byte>();
        var cancellationToken = new CancellationToken(canceled: true);
        await Assert.That(() => XbmEncoder.EncodePacked([0], new(1, 1), new(PointerName, -1, -1), destination, cancellationToken)).Throws<OperationCanceledException>();
        await Assert.That(destination.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Counts symbol occurrences with the exact requested stem length.</summary>
    /// <param name="source">The encoded declarations.</param>
    /// <param name="nameLength">The expected length of the repeated symbol byte.</param>
    /// <returns>The number of complete symbols.</returns>
    private static int CountLongSymbols(ReadOnlySpan<byte> source, int nameLength)
    {
        var count = 0;
        foreach (var range in source.Split((byte)'\n'))
        {
            var line = source[range];
            var first = line.IndexOf((byte)'x');
            if (first >= 0 && line[first..].IndexOfAnyExcept((byte)'x') == nameLength && line[first + nameLength] == (byte)'_')
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Compares the generated bitmap with a separate per-pixel reference.</summary>
    /// <param name="raster">The generated raster.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundtripAsync(Raster raster, CancellationToken cancellationToken)
    {
        const int BitsPerByte = 8;
        var size = raster.Size;
        var stride = ((size.Width - 1) / BitsPerByte) + 1;
        var packedSource = new byte[stride * size.Height];
        var expected = new byte[raster.Pixels.Length];
        MakeReference(raster, packedSource, expected, stride);

        var options = new XbmEncodeOptions("generated_sample", size.Width - 1, size.Height - 1);
        var fromRedGreenBlueAlpha = new ArrayBufferWriter<byte>();
        var fromPacked = new ArrayBufferWriter<byte>();
        XbmEncoder.Encode(raster.Pixels, size, options, fromRedGreenBlueAlpha, cancellationToken);
        XbmEncoder.EncodePacked(packedSource, size, options, fromPacked, cancellationToken);
        var decoded = new byte[expected.Length];
        var information = XbmImages.Decode(fromRedGreenBlueAlpha.WrittenSpan, decoded, cancellationToken);

        await Assert.That(fromPacked.WrittenSpan.SequenceEqual(fromRedGreenBlueAlpha.WrittenSpan)).IsTrue();
        await Assert.That(information).IsEqualTo(new(size, options.HotspotX, options.HotspotY));
        await Assert.That(decoded.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Builds reference outputs one pixel at a time, with one independent bit offset per pixel.</summary>
    /// <param name="raster">The generated source raster.</param>
    /// <param name="packed">Receives the packed input to the monochrome encoder.</param>
    /// <param name="expected">Receives the visible RGBA output to expect.</param>
    /// <param name="stride">The number of packed bytes in one row.</param>
    private static void MakeReference(Raster raster, Span<byte> packed, Span<byte> expected, int stride)
    {
        const int BitsPerByte = 8;
        const int MinimumWhiteSum = 384;
        const int Blue = 2;
        const int Alpha = 3;
        var (width, height) = raster.Size;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var offset = ((y * width) + x) * ImageSize.PixelBytes;
                var input = raster.Pixels.AsSpan(offset, ImageSize.PixelBytes);
                var white = input[0] + input[1] + input[Blue] >= MinimumWhiteSum;
                var output = expected.Slice(offset, ImageSize.PixelBytes);
                output[..Alpha].Fill(white ? byte.MaxValue : (byte)0);
                output[Alpha] = byte.MaxValue;
                if (!white)
                {
                    packed[(y * stride) + (x / BitsPerByte)] |= (byte)(1 << (x % BitsPerByte));
                }
            }
        }
    }

    /// <summary>A deterministic generated RGBA raster.</summary>
    /// <param name="Size">The dimensions.</param>
    /// <param name="Pixels">The packed RGBA8 values.</param>
    private sealed record Raster(ImageSize Size, byte[] Pixels);
}
