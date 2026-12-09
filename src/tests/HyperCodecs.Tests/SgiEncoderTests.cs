// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Sgi;

namespace HyperCodecs.Tests;

/// <summary>Checks the SGI header and the lossless ordering of all four channels.</summary>
public sealed class SgiEncoderTests
{
    /// <summary>The 512-byte SGI header, including reserved bytes.</summary>
    private const int HeaderBytes = 512;

    /// <summary>Matches the header and bottom-up channel data against SGI Image File Format 1.00.</summary>
    /// <param name="cancellationToken">Cancels writing.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_TwoRows_WritesExactVerbatimRedGreenBlueAlpha(CancellationToken cancellationToken)
    {
        const int Width = 5;
        const int Height = 2;
        const byte Prefix = 0xA5;
        const string ExpectedFields = "01DA0001000300050002000400000000000000FF";
        const string ExpectedPlanes = "51617181910111213141526272829202122232425363738393031323334300647484940414243444";
        var pixels = Convert.FromHexString("01020304111213142122232431323334414243445152530061626364717273748182838491929394");
        var output = new ArrayBufferWriter<byte>();
        output.GetSpan(1)[0] = Prefix;
        output.Advance(1);

        SgiEncoder.Encode(pixels, new(Width, Height), output, cancellationToken);

        var expectedHeader = new byte[HeaderBytes];
        Convert.FromHexString(ExpectedFields).CopyTo(expectedHeader.AsSpan());
        await Assert.That(output.WrittenSpan[0]).IsEqualTo(Prefix);
        await Assert.That(output.WrittenSpan.Slice(1, HeaderBytes).SequenceEqual(expectedHeader)).IsTrue();
        await Assert.That(Convert.ToHexString(output.WrittenSpan[(1 + HeaderBytes)..])).IsEqualTo(ExpectedPlanes);
    }

    /// <summary>Checks that RGBA data, including RGB samples under zero alpha, round-trips unchanged.</summary>
    /// <param name="cancellationToken">Cancels sampling and codec operations.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_GeneratedRedGreenBlueAlpha_RoundTripsExactly(CancellationToken cancellationToken)
    {
        const int SampleCount = 128;
        const int MaximumWidth = 129;
        const int MaximumHeight = 17;
        const string Seed = "0N0XIzNsQ0O2";
        var sizes = Gen.Select(Gen.Int[1, MaximumWidth], Gen.Int[1, MaximumHeight], static (width, height) => new ImageSize(width, height));
        var rasters = sizes.SelectMany(static size => Gen.Byte.Array[size.RedGreenBlueAlphaByteCount].Select(pixels => new Raster(size, pixels)));
        await rasters.SampleAsync(raster => AssertRoundTripAsync(raster, cancellationToken), seed: Seed, iter: SampleCount, threads: 1);
    }

    /// <summary>Rejects dimensions outside the on-wire unsigned 16-bit fields before writing.</summary>
    /// <param name="oversizedWidth">Whether the width, rather than the height, exceeds the limit.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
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
        await Assert.That(() => SgiEncoder.Encode(pixels, size, output, cancellationToken)).Throws<ArgumentOutOfRangeException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Honors an existing cancellation before writing the header.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_PreCancelled_LeavesDestinationUnchanged()
    {
        var token = new CancellationToken(canceled: true);
        var output = new ArrayBufferWriter<byte>();
        var pixels = new byte[ImageSize.PixelBytes];
        await Assert.That(() => SgiEncoder.Encode(pixels, new(1, 1), output, token)).Throws<OperationCanceledException>();
        await Assert.That(output.WrittenCount).IsEqualTo(0);
    }

    /// <summary>Compares the decoded raster against the generated dimensions and bytes.</summary>
    /// <param name="raster">The generated raster.</param>
    /// <param name="cancellationToken">Cancels encoding or decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRoundTripAsync(Raster raster, CancellationToken cancellationToken)
    {
        var output = new ArrayBufferWriter<byte>();
        SgiEncoder.Encode(raster.Pixels, raster.Size, output, cancellationToken);
        var restored = new byte[raster.Pixels.Length];
        var size = ImageDecoders.Decode(output.WrittenMemory, restored, cancellationToken);
        await Assert.That(size).IsEqualTo(raster.Size);
        await Assert.That(restored.AsSpan().SequenceEqual(raster.Pixels)).IsTrue();
    }

    /// <summary>A generated raster with packed RGBA8 pixels.</summary>
    /// <param name="Size">The raster dimensions.</param>
    /// <param name="Pixels">The straight-alpha pixels.</param>
    private sealed record Raster(ImageSize Size, byte[] Pixels);
}
