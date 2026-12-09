// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;
using HyperCodecs.Images;
using HyperCodecs.Images.Psd;

namespace HyperCodecs.Tests;

/// <summary>Checks PSD and PSB merged-image layout and pixel decoding.</summary>
public sealed class PsdImageTests
{
    /// <summary>The version using PSB length fields.</summary>
    private const int PsbVersion = 2;

    /// <summary>The number of red-green-blue planes.</summary>
    private const int PlaneRedGreenBlue = 3;

    /// <summary>The number of red-green-blue-alpha planes.</summary>
    private const int PlaneRedGreenBlueAlpha = 4;

    /// <summary>The byte sample depth.</summary>
    private const int SampleDepth = 8;

    /// <summary>The word sample depth.</summary>
    private const int WordDepth = 16;

    /// <summary>The float sample depth.</summary>
    private const int FloatDepth = 32;

    /// <summary>The width of the two-sample predictor and PackBits rows.</summary>
    private const int TestRowWidth = 2;

    /// <summary>The one-byte grayscale scanline used by the truncated ZIP test.</summary>
    private static readonly byte[] OneGraySample = [0x03];

    /// <summary>Compares the independently encoded composites against reference red-green-blue-alpha checksums.</summary>
    /// <param name="name">The ImageMagick fixture name.</param>
    /// <param name="cancellationToken">Cancels fixture I/O and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("image-photoshop-rgb-raw.psd")]
    [Arguments("image-photoshop-rgb-rle.psb")]
    public async Task Decode_IndependentFixture_MatchesCompositeChecksum(string name, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        var input = await File.ReadAllBytesAsync(path, cancellationToken);
        var expected = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(input, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        await Assert.That(ImageDecoders.Decode(input, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(output))).IsEqualTo(expected.Trim());
    }

    /// <summary>Interleaves planar channels with a vector body and a scalar tail.</summary>
    /// <param name="version">One for PSD; two for PSB.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(PsbVersion)]
    public async Task Decode_RawRedGreenBlue_InterleavesChannels(int version, CancellationToken cancellationToken)
    {
        const int width = 33;
        const int height = 2;
        const int area = width * height;
        var size = new ImageSize(width, height);
        var planar = new byte[area * PlaneRedGreenBlue];
        var expected = new byte[size.RedGreenBlueAlphaByteCount];
        for (var index = 0; index < area; index++)
        {
            var blue = (byte)(byte.MaxValue - index);
            planar[index] = (byte)index;
            planar[area + index] = 0x33;
            planar[area + area + index] = blue;
            WriteRedGreenBlueAlpha(expected.AsSpan(index * ImageSize.PixelBytes), (byte)index, 0x33, blue, byte.MaxValue);
        }

        var input = PsdFixtureBytes.Make(new((ushort)version, width, height, PlaneRedGreenBlue, SampleDepth, PsdColor.RedGreenBlue), PsdCompression.Raw, planar, cancellationToken);
        var destination = new byte[expected.Length];
        await Assert.That(ImageDecoders.GetSize(input, cancellationToken)).IsEqualTo(size);
        await Assert.That(ImageDecoders.Decode(input, destination, cancellationToken)).IsEqualTo(size);
        await Assert.That(destination.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the PSB row count table and PackBits repeat and literal packets.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_PsbPackBits_ReadsLengthsAndPacketKinds(CancellationToken cancellationToken)
    {
        byte[] compressed = [0, 0, 0, 0x03, 0, 0, 0, 0x03, 0xFF, 0x0A, 0x80, 1, 0x16, 0x23];
        byte[] expected = [0x0A, 0x0A, 0x0A, 0xFF, 0x0A, 0x0A, 0x0A, 0xFF, 0x16, 0x16, 0x16, 0xFF, 0x23, 0x23, 0x23, 0xFF];
        var input = PsdFixtureBytes.Make(new(PsbVersion, TestRowWidth, TestRowWidth, 1, SampleDepth, PsdColor.Gray), PsdCompression.PackBits, compressed, cancellationToken);
        await AssertDecode(input, expected, cancellationToken);
    }

    /// <summary>Checks zlib inflate and the 8-bit row predictor reset.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ZipBytePrediction_ResetsEachRow(CancellationToken cancellationToken)
    {
        byte[] samples = [0xF0, 0x11, 0x04, 0xFC];
        byte[] expected = [0xF0, 0xF0, 0xF0, 0xFF, 1, 1, 1, 0xFF, 0x04, 0x04, 0x04, 0xFF, 0, 0, 0, 0xFF];
        var compressed = await PsdFixtureBytes.ZipAsync(samples, cancellationToken);
        var input = PsdFixtureBytes.Make(new(1, TestRowWidth, TestRowWidth, 1, SampleDepth, PsdColor.Gray), PsdCompression.ZipPrediction, compressed, cancellationToken);
        await AssertDecode(input, expected, cancellationToken);
    }

    /// <summary>Checks that the word predictor wraps the whole big-endian sample.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ZipWordPrediction_RestoresBigEndianSamples(CancellationToken cancellationToken)
    {
        byte[] predicted = [0xFF, 0xFF, 0x80, 0x01];
        byte[] expected = [0xFF, 0xFF, 0xFF, 0xFF, 0x80, 0x80, 0x80, 0xFF];
        var compressed = await PsdFixtureBytes.ZipAsync(predicted, cancellationToken);
        var input = PsdFixtureBytes.Make(new(1, TestRowWidth, 1, 1, WordDepth, PsdColor.Gray), PsdCompression.ZipPrediction, compressed, cancellationToken);
        await AssertDecode(input, expected, cancellationToken);
    }

    /// <summary>Checks the float predictor's shuffled bytes and nominal quantization.</summary>
    /// <param name="predicted">Whether to write the shuffled delta row or the raw float bytes.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task Decode_ZipFloatSamples_ProducesByteIntensity(bool predicted, CancellationToken cancellationToken)
    {
        byte[] samples = predicted
            ? [0x3F, 0xFF, 0xC2, 0x80, 0x80, 0, 0, 0]
            : [0x3F, 0, 0, 0, 0x3E, 0x80, 0, 0];
        byte[] expected = [0x80, 0x80, 0x80, 0xFF, 0x40, 0x40, 0x40, 0xFF];
        var compressed = await PsdFixtureBytes.ZipAsync(samples, cancellationToken);
        var type = predicted ? PsdCompression.ZipPrediction : PsdCompression.Zip;
        var input = PsdFixtureBytes.Make(new(1, TestRowWidth, 1, 1, FloatDepth, PsdColor.Gray), type, compressed, cancellationToken);
        await AssertDecode(input, expected, cancellationToken);
    }

    /// <summary>Checks that a stored composite alpha plane is decoded without leaking the white matte.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MergedAlpha_RemovesWhiteMatte(CancellationToken cancellationToken)
    {
        byte[] layers = [0, 0, 0, 0, 0, 0, 0, 0, 0x38, 0x42, 0x49, 0x4D, 0x4D, 0x74, 0x72, 0x6E, 0, 0, 0, 0];
        byte[] redGreenBlueAlpha = [0xFF, 0x7F, 0xBF, 0x80];
        byte[] expected = [0xFF, 0, 0x80, 0x80];
        var header = new PsdFixtureLayout(1, 1, 1, PlaneRedGreenBlueAlpha, SampleDepth, PsdColor.RedGreenBlue);
        var input = PsdFixtureBytes.Make(header, PsdCompression.Raw, redGreenBlueAlpha, new(default, default, layers), cancellationToken);
        await AssertDecode(input, expected, cancellationToken);
    }

    /// <summary>Checks that a partial bitmap byte uses the leading bits only.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Bitmap_UsesMostSignificantBits(CancellationToken cancellationToken)
    {
        byte[] expected = [0, 0, 0, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        var input = PsdFixtureBytes.Make(new(1, TestRowWidth, 1, 1, 1, PsdColor.Bitmap), PsdCompression.Raw, [0xBF], cancellationToken);
        await AssertDecode(input, expected, cancellationToken);
    }

    /// <summary>Checks that the inverted black plane attenuates all three cyan-magenta-yellow reflectances.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CyanMagentaYellowBlack_UsesInvertedInkValues(CancellationToken cancellationToken)
    {
        byte[] expected = [0x80, 0, 0x40, 0xFF];
        var input = PsdFixtureBytes.Make(new(1, 1, 1, PlaneRedGreenBlueAlpha, SampleDepth, PsdColor.CyanMagentaYellowBlack), PsdCompression.Raw, [0xFF, 0, 0x80, 0x80], cancellationToken);
        await AssertDecode(input, expected, cancellationToken);
    }

    /// <summary>Checks that neutral Lab at maximum lightness maps to white.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_LabNeutral_ConvertsWhitePoint(CancellationToken cancellationToken)
    {
        byte[] expected = [0xFF, 0xFF, 0xFF, 0xFF];
        var input = PsdFixtureBytes.Make(new(1, 1, 1, PlaneRedGreenBlue, SampleDepth, PsdColor.Lab), PsdCompression.Raw, [0xFF, 0x80, 0x80], cancellationToken);
        await AssertDecode(input, expected, cancellationToken);
    }

    /// <summary>Checks indexed transparency independently of any extra planes.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_IndexedPalette_AppliesTransparentEntry(CancellationToken cancellationToken)
    {
        const int greenOffset = 256;
        const int blueOffset = 512;
        var palette = new byte[PsdPixels.PaletteLength];
        palette[1] = 0x0B;
        palette[greenOffset + 1] = 0x15;
        palette[blueOffset + 1] = 0x1F;
        byte[] resources = [0x38, 0x42, 0x49, 0x4D, 0x04, 0x17, 0, 0, 0, 0, 0, sizeof(ushort), 0, 1];
        byte[] expected = [0x0B, 0x15, 0x1F, 0];
        var input = PsdFixtureBytes.Make(new(1, 1, 1, 1, SampleDepth, PsdColor.Indexed), PsdCompression.Raw, [1], new(palette, resources, default), cancellationToken);
        await AssertDecode(input, expected, cancellationToken);
    }

    /// <summary>Rejects a zlib stream that decodes its row but has no complete trailer.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedZipTrailer_RejectsDocument(CancellationToken cancellationToken)
    {
        var compressed = await PsdFixtureBytes.ZipAsync(OneGraySample, cancellationToken);
        var input = PsdFixtureBytes.Make(new(1, 1, 1, 1, SampleDepth, PsdColor.Gray), PsdCompression.Zip, compressed.AsSpan(0, compressed.Length - 1), cancellationToken);
        var destination = new byte[ImageSize.PixelBytes];
        await Assert.That(() => ImageDecoders.Decode(input, destination, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks raster bytes against explicit expected red-green-blue-alpha values.</summary>
    /// <param name="input">The Photoshop fixture bytes.</param>
    /// <param name="expected">The expected packed bytes in order.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertDecode(byte[] input, byte[] expected, CancellationToken cancellationToken)
    {
        var output = new byte[expected.Length];
        var size = ImageDecoders.GetSize(input, cancellationToken);
        await Assert.That(ImageDecoders.Decode(input, output, cancellationToken)).IsEqualTo(size);
        await Assert.That(output.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Writes the expected reference pixel from independent channel values.</summary>
    /// <param name="pixel">The output pixel.</param>
    /// <param name="red">The red sample.</param>
    /// <param name="green">The green sample.</param>
    /// <param name="blue">The blue sample.</param>
    /// <param name="alpha">The alpha sample.</param>
    private static void WriteRedGreenBlueAlpha(Span<byte> pixel, byte red, byte green, byte blue, byte alpha)
    {
        const int blueShift = 16;
        const int alphaShift = 24;
        BinaryPrimitives.WriteUInt32LittleEndian(pixel, red | ((uint)green << SampleDepth) | ((uint)blue << blueShift) | ((uint)alpha << alphaShift));
    }
}
