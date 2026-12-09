// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks the shared image entry point with shrinkable malformed and mutated inputs.</summary>
public sealed class ImageDecoderProperties
{
    /// <summary>The sample count for each seed image.</summary>
    private const int FixtureSamples = 32;

    /// <summary>The sample count for arbitrary binary input.</summary>
    private const int BinarySamples = 128;

    /// <summary>The maximum length of a generated binary input.</summary>
    private const int MaximumBinaryLength = 512;

    /// <summary>The maximum number of pixels the property test will allocate.</summary>
    private const int MaximumPixels = 262_144;

    /// <summary>The guard length at each end of the passed output span.</summary>
    private const int GuardLength = 16;

    /// <summary>The byte left outside the output span.</summary>
    private const byte Guard = 0xA5;

    /// <summary>Checks arbitrary binary data against the parser and output buffer boundaries.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void ArbitraryInput_RejectsOrKeepsOutputBounded(CancellationToken cancellationToken) =>
        Gen.Byte.Array[0, MaximumBinaryLength].Sample(
            source => KeepsOutputBounded(source, cancellationToken),
            iter: BinarySamples,
            threads: 1);

    /// <summary>Checks prefix truncations and altered bytes in independent image fixtures.</summary>
    /// <param name="fixture">The encoded seed file.</param>
    /// <param name="cancellationToken">Cancels reading and decoding.</param>
    /// <returns>A task that completes when all generated cases pass.</returns>
    [Test]
    [Arguments("image-gradient-split-idat.png")]
    [Arguments("image-indexed-adam7.png")]
    [Arguments("image-progressive.jpg")]
    [Arguments("image-extended-12.jpg")]
    [Arguments("image-lossless-16.jpg")]
    [Arguments("image-lzw-le.tif")]
    [Arguments("image-bigtiff-le.tif")]
    [Arguments("image-cielab-tiled.tif")]
    [Arguments("image-planar-deflate-tiled.tif")]
    [Arguments("image-tiff-fx-f.tif")]
    [Arguments("image-frames.cur")]
    [Arguments("image-png.cur")]
    [Arguments("image-mixed.ico")]
    [Arguments("image-gif89a.gif")]
    [Arguments("image-webp-lossless.webp")]
    [Arguments("image-webp-animated.webp")]
    [Arguments("image-webp-vp8-unfiltered.webp")]
    [Arguments("image-avif-monochrome-palette.avif")]
    [Arguments("image-dcx-pages.dcx")]
    [Arguments("image-group4.djvu")]
    [Arguments("image-ilbm-indexed.lbm")]
    [Arguments("image-ilbm-rgb.lbm")]
    [Arguments("image-jpeg-ls-gray16.jls")]
    [Arguments("image-jpeg-xl-alpha.jxl")]
    [Arguments("image-jpeg-xl-gray.jxl")]
    [Arguments("image-jpeg-xr-color-dc.jxr")]
    [Arguments("image-jpeg-xs-rgb-lossless.jxs")]
    [Arguments("image-jpeg2000-color.jp2")]
    [Arguments("image-netpbm-p7.pam")]
    [Arguments("image-openexr-zip16.exr")]
    [Arguments("image-openexr-tiles.exr")]
    [Arguments("image-pcx-indexed.pcx")]
    [Arguments("image-photoshop-rgb-rle.psb")]
    [Arguments("image-qoi-rgba.qoi")]
    [Arguments("image-sgi-rgba-rle.sgi")]
    [Arguments("image-sun-indexed-rle.ras")]
    [Arguments("image-tga-color-rle.tga")]
    [Arguments("image-x10.xbm")]
    [Arguments("image-hotspot.xpm2")]
    public async Task FixtureMutations_RejectOrKeepOutputBounded(string fixture, CancellationToken cancellationToken)
    {
        var encoded = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture), cancellationToken);
        var lastByte = encoded.Length - 1;
        var mutations = Gen.Select(
            Gen.Int[0, lastByte],
            Gen.Byte[1, byte.MaxValue],
            Gen.Int[0, lastByte],
            Gen.Bool,
            (offset, mask, length, truncate) => new Mutation(offset, mask, truncate ? length : encoded.Length));
        mutations.Sample(mutation => CheckMutation(encoded, mutation, cancellationToken), iter: FixtureSamples, threads: 1);
    }

    /// <summary>Changes one byte and optionally truncates before probing and decoding.</summary>
    /// <param name="encoded">The unchanged reference image.</param>
    /// <param name="mutation">The byte replacement and retained length.</param>
    /// <param name="cancellationToken">Cancels parsing or decoding.</param>
    /// <returns>Whether decoding stays inside the output buffer.</returns>
    private static bool CheckMutation(byte[] encoded, Mutation mutation, CancellationToken cancellationToken)
    {
        var candidate = encoded.ToArray();
        candidate[mutation.Offset] ^= mutation.Mask;
        return KeepsOutputBounded(candidate.AsMemory(0, mutation.Length), cancellationToken);
    }

    /// <summary>Checks dimension consistency and output bounds without allocating large mutated rasters.</summary>
    /// <param name="source">The generated input.</param>
    /// <param name="cancellationToken">Cancels probing and decoding.</param>
    /// <returns>Whether the result stays within the declared bounds.</returns>
    private static bool KeepsOutputBounded(ReadOnlyMemory<byte> source, CancellationToken cancellationToken)
    {
        ImageSize size;
        try
        {
            size = ImageDecoders.GetSize(source.Span, cancellationToken);
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            return true;
        }

        if (size.Width <= 0 || size.Height <= 0)
        {
            return false;
        }

        if ((long)size.Width * size.Height > MaximumPixels)
        {
            return true;
        }

        return CheckOutput(source, size, cancellationToken);
    }

    /// <summary>Decodes into a slice and checks the bytes just outside the slice.</summary>
    /// <param name="source">The generated input.</param>
    /// <param name="size">The dimensions reported during probing.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>Whether dimensions and guard bytes agree.</returns>
    private static bool CheckOutput(ReadOnlyMemory<byte> source, ImageSize size, CancellationToken cancellationToken)
    {
        var length = size.RedGreenBlueAlphaByteCount;
        var output = new byte[length + GuardLength + GuardLength];
        output.AsSpan().Fill(Guard);
        try
        {
            if (ImageDecoders.Decode(source, output.AsSpan(GuardLength, length), cancellationToken) != size)
            {
                return false;
            }
        }
        catch (Exception error) when (error is InvalidDataException or NotSupportedException)
        {
            // Both errors are documented rejection paths; the buffer guards still have to be intact.
        }

        return output.AsSpan(0, GuardLength).IndexOfAnyExcept(Guard) < 0
            && output.AsSpan(GuardLength + length).IndexOfAnyExcept(Guard) < 0;
    }

    /// <summary>A single-byte mutation and the length to pass to the decoder.</summary>
    /// <param name="Offset">The byte to alter.</param>
    /// <param name="Mask">The bits to flip.</param>
    /// <param name="Length">The number of input bytes to retain.</param>
    private readonly record struct Mutation(int Offset, byte Mask, int Length);
}
