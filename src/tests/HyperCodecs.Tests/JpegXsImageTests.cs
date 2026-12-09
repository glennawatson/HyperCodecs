// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.JpegXs;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG XS decoding of synthetic grayscale and RGB codestreams.</summary>
public sealed class JpegXsImageTests
{
    /// <summary>The size of a destination buffer large enough for every small test picture.</summary>
    private const int OutputBytes = 4096;

    /// <summary>The mid-gray sample of an all-zero eight-bit image.</summary>
    private const byte MidGray = 128;

    /// <summary>The first sample of an image whose only coefficient is a negative three.</summary>
    private const byte NegativeThree = 125;

    /// <summary>The first sample of an image whose only coefficient is a negative two.</summary>
    private const byte NegativeTwo = 126;

    /// <summary>The bit depth of the wide samples.</summary>
    private const int WideDepth = 10;

    /// <summary>The width at which every packet header is long.</summary>
    private const int LongHeaderWidth = 32_752;

    /// <summary>The height used to leave precinct rows without every vertical band line.</summary>
    private const int OddHeight = 5;

    /// <summary>The width used for multi-level pictures.</summary>
    private const int LevelWidth = 8;

    /// <summary>The horizontal decomposition depth used for multi-level pictures.</summary>
    private const int Levels = 2;

    /// <summary>The offset of the second component's depth in a three-component table.</summary>
    private const int SecondDepthOffset = 40;

    /// <summary>The offset of the second component's sampling in a three-component table.</summary>
    private const int SecondSamplingOffset = 41;

    /// <summary>The color transform for reversible RGB.</summary>
    private const int RedGreenBlue = 1;

    /// <summary>The color transform for Bayer data.</summary>
    private const int Bayer = 3;

    /// <summary>The number of components in an RGB picture.</summary>
    private const int Three = 3;

    /// <summary>The offset of the last byte of the codestream length from its first byte.</summary>
    private const int LastLengthByte = 3;

    /// <summary>The number of components that no transform describes.</summary>
    private const int Pair = 2;

    /// <summary>The uniform quantizer flag.</summary>
    private const byte Uniform = 0x10;

    /// <summary>The separate sign flag.</summary>
    private const byte SeparateSigns = 0x04;

    /// <summary>The raw count flag.</summary>
    private const byte RawAllowed = 0x40;

    /// <summary>The long packet header flag.</summary>
    private const byte LongHeader = 0x80;

    /// <summary>The coefficient precision below the component depth.</summary>
    private const int TooLowPrecision = 7;

    /// <summary>The coefficient precision above the supported range.</summary>
    private const int TooHighPrecision = 21;

    /// <summary>A picture with one dense coefficient group of a single sample.</summary>
    private static readonly JpegXsTestOptions Single = new() { Width = 1, Height = 1, Quantization = 1, Dense = true };

    /// <summary>The default grayscale picture.</summary>
    private static readonly JpegXsTestOptions Plain = new();

    /// <summary>A reversible RGB picture.</summary>
    private static readonly JpegXsTestOptions Rgb = new() { Components = Three, Transform = RedGreenBlue };

    /// <summary>Supplies streams that decode to a single known sample value.</summary>
    /// <returns>The stream, the expected first sample, and the pixel count.</returns>
    public static IEnumerable<Func<JpegXsSample>> KnownSamples()
    {
        yield return static () => new("zero coefficients", new() { Width = LevelWidth }, MidGray);
        yield return static () => new("zero coefficients with levels", new() { Width = LevelWidth, Horizontal = Levels, Vertical = 1 }, MidGray);
        yield return static () => new("zero coefficients with odd rows", new() { Width = LevelWidth, Height = OddHeight, Horizontal = Levels, Vertical = Levels }, MidGray);
        yield return static () => new("zero coefficients with long headers", new() { Width = LevelWidth, Flags = LongHeader }, MidGray);
        yield return static () => new("zero coefficients at the long header width", new() { Width = LongHeaderWidth, Height = 1 }, MidGray);
        yield return static () => new("zero wide samples", new() { Width = LevelWidth, Depth = WideDepth, Precision = WideDepth }, MidGray);
        yield return static () => new("zero wide RGB samples", Rgb with { Width = LevelWidth, Depth = WideDepth, Precision = WideDepth }, MidGray);
        yield return static () => new("zero RGB samples", Rgb with { Width = LevelWidth }, MidGray);
        yield return static () => new("midpoint quantization", Single with { Dense = false }, MidGray);
        yield return static () => new("non-uniform dequantization", Single, NegativeThree);
        yield return static () => new("uniform dequantization", Single with { Flags = Uniform }, NegativeTwo);
        yield return static () => new("separate signs", Single with { Flags = SeparateSigns }, NegativeThree);
        yield return static () => new("raw counts", Single with { Flags = RawAllowed }, NegativeThree);
        yield return static () => new("raw counts of zero", Single with { Flags = RawAllowed, Dense = false }, MidGray);
    }

    /// <summary>Supplies streams that use a feature the decoder does not support.</summary>
    /// <returns>The streams.</returns>
    public static IEnumerable<Func<JpegXsCorruption>> UnsupportedStreams()
    {
        yield return static () => new("precinct width", Plain, JpegXsTestStream.PrecinctWidthOffset, [0x00, 0x08]);
        yield return static () => new("slice mode", Plain, JpegXsTestStream.TransformOffset, [0x10]);
        yield return static () => new("optional coding marker", Plain with { ExtraMarkers = [0xFF, 0x17, 0x00, 0x02] }, 0, []);
        yield return static () => new("Bayer transform", Plain with { Transform = Bayer }, 0, []);
        yield return static () => new("two components", Plain with { Components = Pair }, 0, []);
        yield return static () => new("grayscale with the RGB transform", Plain with { Transform = RedGreenBlue }, 0, []);
        yield return static () => new("RGB without the transform", Plain with { Components = Three }, 0, []);
        yield return static () => new("mixed component depth", Rgb, SecondDepthOffset, [0x09]);
        yield return static () => new("subsampled component", Rgb, SecondSamplingOffset, [0x21]);
    }

    /// <summary>Supplies streams whose picture parameters are out of range.</summary>
    /// <returns>The streams.</returns>
    public static IEnumerable<Func<JpegXsCorruption>> InvalidCodingParameters()
    {
        yield return static () => new("precision below the depth", Plain with { Precision = TooLowPrecision }, 0, []);
        yield return static () => new("precision above the maximum", Plain with { Precision = TooHighPrecision }, 0, []);
        yield return static () => new("fractional bits above the maximum", Plain, JpegXsTestStream.FractionalOffset, [0x94]);
        yield return static () => new("reserved coding flag", Plain with { Flags = 0x02 }, 0, []);
        yield return static () => new("codestream length mismatch", Plain with { DeclareLength = true }, JpegXsTestStream.LengthOffset + LastLengthByte, [0x01]);
        yield return static () => new("no horizontal room for the levels", Plain with { Width = 1, Horizontal = 1, HeaderOnly = true }, 0, []);
        yield return static () => new("no vertical room for the levels", Plain with { Height = 1, Horizontal = 1, Vertical = 1, HeaderOnly = true }, 0, []);
    }

    /// <summary>Decodes known coefficients to known pixels.</summary>
    /// <param name="sample">The sample.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(KnownSamples))]
    public async Task Decode_KnownCoefficients_WritesExpectedPixels(JpegXsSample sample, CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(sample.Options);
        var output = new byte[sample.Options.Width * sample.Options.Height * ImageSize.PixelBytes];
        var size = JpegXsImage.Decode(source, output, cancellationToken);
        await Assert.That(size).IsEqualTo(new(sample.Options.Width, sample.Options.Height));
        await Assert.That(output[0]).IsEqualTo(sample.Expected);
        await Assert.That(output[^1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Rejects a destination that cannot hold the picture.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    public async Task Decode_DestinationTooSmall_ThrowsArgumentOutOfRange(CancellationToken cancellationToken)
    {
        var source = JpegXsTestStream.Build(Plain);
        await Assert.That(() => JpegXsImage.Decode(source, new byte[1], cancellationToken)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects unsupported layouts and coding tools.</summary>
    /// <param name="corruption">The stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(UnsupportedStreams))]
    public async Task Decode_UnsupportedFeature_ThrowsNotSupported(JpegXsCorruption corruption, CancellationToken cancellationToken)
    {
        var source = corruption.Apply();
        var output = new byte[OutputBytes];
        await Assert.That(() => JpegXsImage.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects out-of-range picture parameters.</summary>
    /// <param name="corruption">The stream.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the test.</returns>
    [Test]
    [MethodDataSource(nameof(InvalidCodingParameters))]
    public async Task Decode_InvalidCodingParameters_ThrowsInvalidData(JpegXsCorruption corruption, CancellationToken cancellationToken)
    {
        var source = corruption.Apply();
        var output = new byte[OutputBytes];
        await Assert.That(() => JpegXsImage.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }
}
