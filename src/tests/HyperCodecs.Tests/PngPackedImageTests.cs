// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Png;

namespace HyperCodecs.Tests;

/// <summary>Checks PNG decoding at the recorded precision and layout without an intermediate expanded raster.</summary>
public sealed class PngPackedImageTests
{
    /// <summary>The number of generated cases per layout.</summary>
    private const int Cases = 96;

    /// <summary>A byte that must remain in the destination stride padding.</summary>
    private const byte Padding = 0xA5;

    /// <summary>The number of spare bytes at each destination row boundary.</summary>
    private const int Gap = 3;

    /// <summary>Checks that palette RGB bytes and independent tRNS samples remain available.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_IndexedImage_PreservesIndicesAndPalette(CancellationToken token)
    {
        const int Width = 5;
        const int Depth = 2;
        const byte LastPaletteIndex = 2;
        var encoded = new ArrayBufferWriter<byte>();
        PngEncoder.EncodeIndexed([0, 1, LastPaletteIndex, 1, LastPaletteIndex], new(Width, 1), Width, [0x11, 0x22, 0x33, 0x80, 0x44, 0x55, 0x66, 0x00, 0x77, 0x88, 0x99, 0xFF], false, encoded, token);
        var image = PngDecoder.OpenPacked(encoded.WrittenMemory, token);
        var target = new byte[image.ByteCount];
        image.Decode(target, token);
        await Assert.That(image.ColorType == PngColorType.Indexed && image.BitDepth == Depth && image.Channels == 1
            && image.Palette.SequenceEqual<byte>([0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77, 0x88, 0x99])
            && image.Transparency.SequenceEqual<byte>([0x80, 0x00])).IsTrue();
        await Assert.That(target.AsSpan().SequenceEqual<byte>([0x19, 0x80])).IsTrue();
    }

    /// <summary>Rejects invalid caller buffers before starting inflation.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InvalidDestination_Throws(CancellationToken token)
    {
        const int Width = 2;
        var encoded = new ArrayBufferWriter<byte>();
        PngEncoder.EncodeGrayscale([1, 1], new(Width, 1), Width, PngGrayscaleDepth.One, false, encoded, token);
        var bytes = encoded.WrittenSpan.ToArray();
        await Assert.That(() => PngDecoder.OpenPacked(bytes, token).Decode(bytes, token)).Throws<ArgumentException>();
        await Assert.That(() => PngDecoder.OpenPacked(bytes, token).Decode([], token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => PngDecoder.OpenPacked(bytes, token).Decode([0], 0, token)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(() => default(PngPackedImage).Decode([], token)).Throws<InvalidOperationException>();
        await Assert.That(static () => default(PngPackedImage).ByteCount).Throws<InvalidDataException>();
    }

    /// <summary>Compares original grayscale samples across byte boundaries and Adam7 passes.</summary>
    /// <param name="depth">The encoded grayscale bit depth.</param>
    /// <param name="interlaced">Whether to encode Adam7 passes.</param>
    /// <param name="token">Cancels the round trips.</param>
    [Test]
    [Arguments(PngGrayscaleDepth.One, false)]
    [Arguments(PngGrayscaleDepth.One, true)]
    [Arguments(PngGrayscaleDepth.Two, false)]
    [Arguments(PngGrayscaleDepth.Two, true)]
    [Arguments(PngGrayscaleDepth.Four, false)]
    [Arguments(PngGrayscaleDepth.Four, true)]
    [Arguments(PngGrayscaleDepth.Eight, true)]
    public void Decode_GeneratedGrayscale_PreservesPackedSamples(PngGrayscaleDepth depth, bool interlaced, CancellationToken token)
    {
        const int MaximumWidth = 259;
        const int MaximumHeight = 11;
        Gen.Byte.Array[(MaximumWidth * MaximumHeight) + sizeof(ushort)].Sample(
            bytes =>
            {
                var size = new ImageSize((bytes[0] % MaximumWidth) + 1, (bytes[1] % MaximumHeight) + 1);
                var samples = bytes.AsSpan(sizeof(ushort), size.Width * size.Height);
                return GrayRoundTrip(samples, size, depth, interlaced, token);
            },
            iter: Cases,
            threads: 1);
    }

    /// <summary>Compares all bytes of generated sixteen-bit RGB rows, including odd-width Adam7 passes.</summary>
    /// <param name="interlaced">Whether to encode Adam7 passes.</param>
    /// <param name="token">Cancels the round trips.</param>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public void Decode_GeneratedRedGreenBlue16_PreservesNetworkOrder(bool interlaced, CancellationToken token)
    {
        const int Width = 35;
        const int Height = 9;
        const int Channels = 3;
        const int Stride = Width * Channels;
        Gen.Byte.Array[Stride * Height * sizeof(ushort)].Sample(
            bytes =>
            {
                var samples = new ushort[Stride * Height];
                for (var index = 0; index < samples.Length; index++)
                {
                    samples[index] = BinaryPrimitives.ReadUInt16BigEndian(bytes.AsSpan(index * sizeof(ushort)));
                }

                var encoded = new ArrayBufferWriter<byte>();
                PngEncoder.Encode16(samples, new(Width, Height), Stride, Png16BitLayout.RedGreenBlue, interlaced, encoded, token);
                var output = new byte[bytes.Length];
                PngDecoder.OpenPacked(encoded.WrittenMemory, token).Decode(output, token);
                return output.AsSpan().SequenceEqual(bytes);
            },
            iter: Cases,
            threads: 1);
    }

    /// <summary>Checks each generated sample and the untouched bytes after each packed output row.</summary>
    /// <param name="samples">The generated grayscale samples, before masking to the encoded depth.</param>
    /// <param name="size">The dimensions of the image.</param>
    /// <param name="depth">The encoded grayscale depth.</param>
    /// <param name="interlaced">Whether the fixture uses Adam7.</param>
    /// <param name="token">Cancels the round trip.</param>
    /// <returns>Whether the returned native raster is exact.</returns>
    private static bool GrayRoundTrip(Span<byte> samples, ImageSize size, PngGrayscaleDepth depth, bool interlaced, CancellationToken token)
    {
        var bits = 1 << (int)depth;
        var mask = (1 << bits) - 1;
        foreach (ref var value in samples)
        {
            value &= (byte)mask;
        }

        var encoded = new ArrayBufferWriter<byte>();
        PngEncoder.EncodeGrayscale(samples, size, size.Width, depth, interlaced, encoded, token);
        var image = PngDecoder.OpenPacked(encoded.WrittenMemory, token);
        var rowBytes = (int)image.RowBytes;
        var stride = rowBytes + Gap;
        var output = new byte[stride * size.Height];
        output.AsSpan().Fill(Padding);
        image.Decode(output, stride, token);
        for (var y = 0; y < size.Height; y++)
        {
            var row = output.AsSpan(y * stride, stride);
            var expected = new byte[rowBytes];
            for (var x = 0; x < size.Width; x++)
            {
                var bit = x * bits;
                var shift = PngHeader.ByteBits - bits - (bit % PngHeader.ByteBits);
                expected[bit / PngHeader.ByteBits] |= (byte)(samples[(y * size.Width) + x] << shift);
            }

            if (!row[..rowBytes].SequenceEqual(expected) || row[rowBytes..].ContainsAnyExcept(Padding))
            {
                return false;
            }
        }

        return true;
    }
}
