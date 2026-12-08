// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Fuzzes DDS dimensions, mip chains, compressed samples and invalid file lengths.</summary>
public sealed class DdsImagesFuzzTests
{
    /// <summary>The largest dimension used in generated images.</summary>
    private const int MaximumDimension = 33;

    /// <summary>The number of samples per property.</summary>
    private const int Cases = 160;

    /// <summary>Fuzzes lossless round trips with arbitrary pixels and partial mip chains.</summary>
    /// <param name="cancellationToken">Cancels generation, encoding and decoding.</param>
    [Test]
    public void Encode_LosslessMipmapChains_RoundTrip(CancellationToken cancellationToken)
    {
        var sizes = Gen.Select(Gen.Int[1, MaximumDimension], Gen.Int[1, MaximumDimension], static (width, height) => new ImageSize(width, height));
        var layouts = Gen.Select(
            sizes,
            Gen.Int[0, (int)DdsEncoding.RedGreenBlueAlpha32Dx10],
            Gen.Byte,
            static (size, encoding, levels) => new LosslessLayout(size, (DdsEncoding)encoding, levels));
        var samples = Gen.SelectMany(layouts, static layout =>
        {
            var levels = 1 + (layout.Levels % MipmapCount(layout.Size));
            return Gen.Byte.Array[ChainLength(layout.Size, levels)]
                .Select(pixels => new DdsSample(layout.Size, layout.Encoding, levels, pixels));
        });
        samples.Sample(sample => RoundTripsExactly(sample, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Fuzzes odd dimensions and checks every BC encoder's preserved channel extrema.</summary>
    /// <param name="cancellationToken">Cancels generation, encoding and decoding.</param>
    [Test]
    public void Encode_BcExtrema_PreservesRepresentableSamples(CancellationToken cancellationToken)
    {
        var samples = Gen.Select(
            Gen.Int[1, MaximumDimension],
            Gen.Int[1, MaximumDimension],
            Gen.Int[(int)DdsEncoding.Bc1, (int)DdsEncoding.Bc5Signed],
            Gen.Byte,
            static (width, height, encoding, channels) => new BlockSample(new(width, height), (DdsEncoding)encoding, channels));
        samples.Sample(sample => PreservesBlockExtrema(sample, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Fuzzes truncation across the file headers, blocks and scanline data.</summary>
    /// <param name="cancellationToken">Cancels generation, encoding and decoding.</param>
    [Test]
    public void Decode_TruncatedFiles_ReportsInvalidData(CancellationToken cancellationToken)
    {
        ImageSize size = new(0x5, 0x7);
        var samples = Gen.Select(
            Gen.Int[0, (int)DdsEncoding.Bc7],
            Gen.UInt,
            static (encoding, position) => new Truncation((DdsEncoding)encoding, position));
        samples.Sample(sample => RejectsTruncation(size, sample, cancellationToken), iter: Cases, threads: 1);
    }

    /// <summary>Checks that lossless levels round trip and keep their original dimensions.</summary>
    /// <param name="sample">The generated input and encoder options.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>Whether all levels match the source.</returns>
    private static bool RoundTripsExactly(DdsSample sample, CancellationToken cancellationToken)
    {
        var writer = new ArrayBufferWriter<byte>();
        DdsImages.EncodeMipmapChain(sample.Pixels, sample.Size, sample.Levels, sample.Encoding, writer, cancellationToken);
        var decoded = new byte[sample.Size.RedGreenBlueAlphaByteCount];
        var offset = 0;
        for (var level = 0; level < sample.Levels; level++)
        {
            var expected = SizeAt(sample.Size, level);
            var count = expected.RedGreenBlueAlphaByteCount;
            if (DdsImages.Decode(writer.WrittenSpan, level, decoded, cancellationToken) != expected
                || !sample.Pixels.AsSpan(offset, count).SequenceEqual(decoded.AsSpan(0, count)))
            {
                return false;
            }

            offset += count;
        }

        return DdsImages.GetMipmapLevelCount(writer.WrittenSpan, cancellationToken) == sample.Levels;
    }

    /// <summary>Checks retained channels for a uniform image of representable extrema.</summary>
    /// <param name="sample">The generated input size, format and channel choices.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>Whether all output samples have the expected RGBA values.</returns>
    private static bool PreservesBlockExtrema(BlockSample sample, CancellationToken cancellationToken)
    {
        var red = Extreme(sample.Channels, 0x1);
        var green = Extreme(sample.Channels, 0x2);
        var blue = Extreme(sample.Channels, 0x4);
        var alpha = Extreme(sample.Channels, 0x8);
        if (sample.Encoding == DdsEncoding.Bc1)
        {
            // Punch-through BC1 has no RGB values for transparent pixels.
            red &= alpha;
            green &= alpha;
            blue &= alpha;
        }

        ReadOnlySpan<byte> pixel = [red, green, blue, alpha];
        var source = new byte[sample.Size.RedGreenBlueAlphaByteCount];
        for (var offset = 0; offset < source.Length; offset += ImageSize.PixelBytes)
        {
            pixel.CopyTo(source.AsSpan(offset));
        }

        var writer = new ArrayBufferWriter<byte>();
        DdsImages.Encode(source, sample.Size, sample.Encoding, writer, cancellationToken);
        var decoded = new byte[source.Length];
        if (DdsImages.Decode(writer.WrittenSpan, decoded, cancellationToken) != sample.Size)
        {
            return false;
        }

        ReadOnlySpan<byte> expected = sample.Encoding switch
        {
            DdsEncoding.Bc4Unsigned or DdsEncoding.Bc4Signed => [red, 0, 0, byte.MaxValue],
            DdsEncoding.Bc5Unsigned or DdsEncoding.Bc5Signed => [red, green, 0, byte.MaxValue],
            _ => [red, green, blue, alpha],
        };
        for (var offset = 0; offset < decoded.Length; offset += ImageSize.PixelBytes)
        {
            if (!expected.SequenceEqual(decoded.AsSpan(offset, ImageSize.PixelBytes)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Checks that a prefix ends with a file-data error rather than an indexing error.</summary>
    /// <param name="size">The generated file's dimensions.</param>
    /// <param name="sample">The generated format and cut position.</param>
    /// <param name="cancellationToken">Cancels encoding and decoding.</param>
    /// <returns>Whether the decoder classifies the prefix as invalid.</returns>
    private static bool RejectsTruncation(ImageSize size, Truncation sample, CancellationToken cancellationToken)
    {
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var writer = new ArrayBufferWriter<byte>();
        DdsImages.Encode(pixels, size, sample.Encoding, writer, cancellationToken);
        var cut = (int)(sample.Position % (uint)writer.WrittenCount);
        try
        {
            _ = DdsImages.Decode(writer.WrittenSpan[..cut], pixels, cancellationToken);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    /// <summary>Returns either endpoint of an eight-bit sample according to a bit in the seed.</summary>
    /// <param name="channels">The generated channel choices.</param>
    /// <param name="mask">The channel's selection bit.</param>
    /// <returns>Zero or maximum sample value.</returns>
    private static byte Extreme(byte channels, byte mask) => (channels & mask) == 0 ? byte.MinValue : byte.MaxValue;

    /// <summary>Computes the number of levels to a one-by-one image.</summary>
    /// <param name="size">The top mip dimensions.</param>
    /// <returns>The complete mip count.</returns>
    private static int MipmapCount(ImageSize size) => 1 + System.Numerics.BitOperations.Log2((uint)Math.Max(size.Width, size.Height));

    /// <summary>Computes the packed source length for the specified levels.</summary>
    /// <param name="size">The top mip dimensions.</param>
    /// <param name="levels">The number of levels.</param>
    /// <returns>The packed RGBA length across all levels.</returns>
    private static int ChainLength(ImageSize size, int levels)
    {
        var length = 0;
        for (var level = 0; level < levels; level++)
        {
            length += SizeAt(size, level).RedGreenBlueAlphaByteCount;
        }

        return length;
    }

    /// <summary>Computes the dimensions of a requested level.</summary>
    /// <param name="size">The top mip dimensions.</param>
    /// <param name="level">The requested mip level.</param>
    /// <returns>The mip dimensions.</returns>
    private static ImageSize SizeAt(ImageSize size, int level) => new(Math.Max(1, size.Width >> level), Math.Max(1, size.Height >> level));

    /// <summary>Describes a generated lossless texture before pixel data is added.</summary>
    /// <param name="Size">The largest mip size.</param>
    /// <param name="Encoding">The lossless format.</param>
    /// <param name="Levels">An unbounded value to turn into a valid mip count.</param>
    private readonly record struct LosslessLayout(ImageSize Size, DdsEncoding Encoding, byte Levels);

    /// <summary>Describes a uniform block-encoded texture.</summary>
    /// <param name="Size">The dimensions.</param>
    /// <param name="Encoding">The block storage format.</param>
    /// <param name="Channels">Selects the minimum or maximum of each input channel.</param>
    private readonly record struct BlockSample(ImageSize Size, DdsEncoding Encoding, byte Channels);

    /// <summary>Describes a file prefix to test.</summary>
    /// <param name="Encoding">The storage format.</param>
    /// <param name="Position">An unbounded value to turn into a file offset.</param>
    private readonly record struct Truncation(DdsEncoding Encoding, uint Position);

    /// <summary>Describes a generated lossless texture.</summary>
    /// <param name="Size">The largest mip size.</param>
    /// <param name="Encoding">The lossless format.</param>
    /// <param name="Levels">The number of supplied levels.</param>
    /// <param name="Pixels">The packed mip chain.</param>
    private sealed record DdsSample(ImageSize Size, DdsEncoding Encoding, int Levels, byte[] Pixels);
}
