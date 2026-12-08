// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the validation of explicit subband quantization steps.</summary>
public sealed class Jpeg2000EncodeQuantizationTests
{
    /// <summary>A valid step.</summary>
    private const float Valid = 1F;

    /// <summary>A step below the minimum.</summary>
    private const float TooSmall = 0.01F;

    /// <summary>A step above the maximum.</summary>
    private const float TooLarge = 1000F;

    /// <summary>Accepts an empty table and a valid table.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ValidateSubbandSteps_ValidTable_DoesNotThrow()
    {
        await Assert.That(static () => Jpeg2000EncodeQuantization.ValidateSubbandSteps([], 0, 0)).ThrowsNothing();
        await Assert.That(static () => Jpeg2000EncodeQuantization.ValidateSubbandSteps([Valid], 0, Valid)).ThrowsNothing();
    }

    /// <summary>Round-trips narrow and wide samples through explicit per-subband steps.</summary>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Encode_ExplicitSubbandSteps_RoundTripsWithinTheSteps(CancellationToken token)
    {
        const int Side = 8;
        const int Spread = 29;
        const int Tolerance = 8;
        const int Centre = 127;
        var size = new ImageSize(Side, Side);
        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = 1, QuantizationStep = Valid, SubbandQuantizationSteps = new[] { Valid, Valid, Valid, Valid } };
        var samples = new int[Side * Side];
        var wideSamples = new long[Side * Side];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = ((index * Spread) % byte.MaxValue) - Centre;
            wideSamples[index] = samples[index];
        }

        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, true))];
        var narrow = new ArrayBufferWriter<byte>();
        var wide = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, narrow, token);
        Jpeg2000Encoder.EncodeWidePlanarCodestream(wideSamples, size, planes, options, wide, token);
        var decodedNarrow = new int[samples.Length];
        var decodedWide = new long[samples.Length];
        _ = Jpeg2000Decoder.DecodePlanar(narrow.WrittenSpan, decodedNarrow, token);
        _ = Jpeg2000Decoder.DecodeWidePlanar(wide.WrittenSpan, decodedWide, token);

        var worst = 0L;
        for (var index = 0; index < samples.Length; index++)
        {
            worst = Math.Max(worst, Math.Max(Math.Abs(decodedNarrow[index] - samples[index]), Math.Abs(decodedWide[index] - samples[index])));
        }

        await Assert.That(worst).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Skips the empty subbands of images that are one sample wide or tall.</summary>
    /// <param name="width">The image width.</param>
    /// <param name="height">The image height.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, 0x5)]
    [Arguments(0x5, 1)]
    [Arguments(1, 1)]
    public async Task Encode_ExplicitSubbandStepsOnANarrowImage_SkipsEmptyBands(int width, int height, CancellationToken token)
    {
        const int Tolerance = 0x10;
        const int Level = 1;
        const int Gray = 0x30;
        var size = new ImageSize(width, height);
        var options = Jpeg2000EncodingOptions.Default with { DecompositionLevels = Level, QuantizationStep = Valid, SubbandQuantizationSteps = new[] { Valid, Valid, Valid, Valid } };
        var samples = new int[width * height];
        samples.AsSpan().Fill(Gray);
        Jpeg2000ComponentPlane[] planes = [new(size, 0, 0, 0, 1, 1, new(Jpeg2000SamplePrecision.ByteBits, true))];
        var writer = new ArrayBufferWriter<byte>();
        Jpeg2000Encoder.EncodePlanarCodestream(samples, size, planes, options, writer, token);
        var decoded = new int[samples.Length];

        _ = Jpeg2000Decoder.DecodePlanar(writer.WrittenSpan, decoded, token);

        await Assert.That(Math.Abs(decoded[0] - Gray)).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Rejects a missing default step, a wrong table length and steps that are invalid or out of range.</summary>
    /// <param name="step">The step in the table.</param>
    /// <param name="levels">The number of decompositions.</param>
    /// <param name="defaultStep">The uniform step.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Valid, 0, 0F)]
    [Arguments(Valid, 1, Valid)]
    [Arguments(float.NaN, 0, Valid)]
    [Arguments(TooSmall, 0, Valid)]
    [Arguments(TooLarge, 0, Valid)]
    public async Task ValidateSubbandSteps_InvalidTable_Throws(float step, int levels, float defaultStep) =>
        await Assert.That(() => Jpeg2000EncodeQuantization.ValidateSubbandSteps([step], levels, defaultStep)).Throws<ArgumentOutOfRangeException>();
}
