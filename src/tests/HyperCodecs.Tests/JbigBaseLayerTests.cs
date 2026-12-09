// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using TUnit.Assertions.Enums;

namespace HyperCodecs.Tests;

/// <summary>Checks base-layer decoding with the template, typical prediction and adaptive pixel options that the product encoder never writes.</summary>
public sealed class JbigBaseLayerTests
{
    /// <summary>The width of the generated image.</summary>
    private const int Width = 21;

    /// <summary>The height of the generated image, spanning three stripes.</summary>
    private const int Height = 7;

    /// <summary>The number of rows in each stripe.</summary>
    private const int StripeRows = 3;

    /// <summary>The seed of the repeatable image.</summary>
    private const int Seed = 0x5EED;

    /// <summary>The horizontal adaptive pixel limit.</summary>
    private const byte LimitX = 16;

    /// <summary>The vertical adaptive pixel limit.</summary>
    private const byte LimitY = 4;

    /// <summary>The row of a template change in the second stripe row.</summary>
    private const uint SecondRow = 1;

    /// <summary>The row of a template change in the third stripe row.</summary>
    private const uint ThirdRow = 2;

    /// <summary>The offset of an adaptive pixel on the current row, left of any context pixel.</summary>
    private const int FarEnough = -8;

    /// <summary>The offset of an adaptive pixel to the right.</summary>
    private const int Right = 2;

    /// <summary>The offset of the alpha byte in a pixel.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The distance to a pixel that no template could reach.</summary>
    private const int FarLeft = -17;

    /// <summary>A row that does not exist in any stripe.</summary>
    private const uint MissingRow = 40;

    /// <summary>Checks that each template and prediction mode decodes the image that was coded with it.</summary>
    /// <param name="twoLine">Whether the stream uses the two-line template.</param>
    /// <param name="typical">Whether the stream uses typical prediction.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public Task Decode_TemplateAndPredictionModes_RoundTripsTheImage(bool twoLine, bool typical, CancellationToken cancellationToken) =>
        AssertRoundTripAsync(new(StripeRows, twoLine, typical, 0, 0, []), cancellationToken);

    /// <summary>Checks that valid adaptive pixel positions are honored in either template.</summary>
    /// <param name="twoLine">Whether the stream uses the two-line template.</param>
    /// <param name="x">The horizontal offset of the adaptive pixel.</param>
    /// <param name="y">The vertical offset of the adaptive pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, -8, 0)]
    [Arguments(false, -3, 1)]
    [Arguments(false, 2, 1)]
    [Arguments(false, 2, 2)]
    [Arguments(false, -5, 2)]
    [Arguments(false, -1, 3)]
    [Arguments(true, -8, 0)]
    [Arguments(true, -4, 1)]
    [Arguments(true, 0, 2)]
    [Arguments(true, 0, 0)]
    public Task Decode_AdaptivePixelMove_RoundTripsTheImage(bool twoLine, int x, int y, CancellationToken cancellationToken) =>
        AssertRoundTripAsync(new(StripeRows, twoLine, true, LimitX, LimitY, [new(SecondRow, x, y)]), cancellationToken);

    /// <summary>Checks that successive template changes each take effect.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public Task Decode_SuccessiveAdaptivePixelMoves_RoundTripsTheImage(CancellationToken cancellationToken) =>
        AssertRoundTripAsync(new(StripeRows, false, false, LimitX, LimitY, [new(SecondRow, FarEnough, 0), new(ThirdRow, Right, Right)]), cancellationToken);

    /// <summary>Checks that an adaptive pixel on a context pixel, beyond a limit or in the future is refused.</summary>
    /// <param name="twoLine">Whether the stream uses the two-line template.</param>
    /// <param name="x">The horizontal offset of the adaptive pixel.</param>
    /// <param name="y">The vertical offset of the adaptive pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, -2, 0)]
    [Arguments(false, 0, 1)]
    [Arguments(false, 1, 2)]
    [Arguments(true, -4, 0)]
    [Arguments(true, -3, 1)]
    [Arguments(false, FarLeft, 0)]
    [Arguments(false, -8, LimitY + 1)]
    public async Task Decode_InvalidAdaptivePixel_ThrowsInvalidData(bool twoLine, int x, int y, CancellationToken cancellationToken)
    {
        var samples = Samples();
        var encoded = JbigTestStream.Encode(samples, new(Width, Height), new(StripeRows, twoLine, true, LimitX, LimitY, [new(SecondRow, x, y)]), cancellationToken);
        var output = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        await Assert.That(() => JbigImages.Decode(encoded, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a template change for a row that is not in its stripe, or that is out of order, is refused.</summary>
    /// <param name="first">The row of the first change.</param>
    /// <param name="second">The row of the second change.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(MissingRow, MissingRow + 1)]
    [Arguments(SecondRow, SecondRow)]
    [Arguments(ThirdRow, SecondRow)]
    [Arguments(uint.MaxValue, uint.MaxValue)]
    public async Task Decode_MisplacedTemplateChange_ThrowsInvalidData(uint first, uint second, CancellationToken cancellationToken)
    {
        var samples = Samples();
        var encoded = JbigTestStream.Encode(samples, new(Width, Height), new(StripeRows, false, true, LimitX, LimitY, [new(first, FarEnough, 0), new(second, FarEnough, 0)]), cancellationToken);
        var output = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        await Assert.That(() => JbigImages.Decode(encoded, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Codes the generated image, decodes it and compares every pixel.</summary>
    /// <param name="options">The coding options.</param>
    /// <param name="cancellationToken">Cancels coding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    private static async Task AssertRoundTripAsync(JbigTestStreamOptions options, CancellationToken cancellationToken)
    {
        var samples = Samples();
        var size = new ImageSize(Width, Height);
        var encoded = JbigTestStream.Encode(samples, size, options, cancellationToken);
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = JbigImages.Decode(encoded, output, cancellationToken);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(output).IsEquivalentTo(ToRedGreenBlueAlpha(samples), CollectionOrdering.Matching);
    }

    /// <summary>Makes a repeatable image with repeated rows, so that typical prediction is exercised.</summary>
    /// <returns>The samples, where one is black.</returns>
    private static byte[] Samples()
    {
        var samples = new byte[Width * Height];
        var random = new SeededRandom(Seed);
        random.NextBytes(samples);
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] &= 1;
        }

        samples.AsSpan(Width, Width).CopyTo(samples.AsSpan(Width + Width, Width));
        samples.AsSpan(0, Width).Clear();
        samples.AsSpan(Width * StripeRows, Width).Clear();
        samples.AsSpan(Width * (StripeRows + 1), Width).Clear();
        return samples;
    }

    /// <summary>Expands samples to opaque black and white pixels.</summary>
    /// <param name="samples">The samples.</param>
    /// <returns>The packed pixels.</returns>
    private static byte[] ToRedGreenBlueAlpha(byte[] samples)
    {
        var pixels = new byte[samples.Length * sizeof(uint)];
        for (var index = 0; index < samples.Length; index++)
        {
            var value = samples[index] == 0 ? byte.MaxValue : (byte)0;
            pixels.AsSpan(index * sizeof(uint), sizeof(uint)).Fill(value);
            pixels[(index * sizeof(uint)) + AlphaOffset] = byte.MaxValue;
        }

        return pixels;
    }
}
