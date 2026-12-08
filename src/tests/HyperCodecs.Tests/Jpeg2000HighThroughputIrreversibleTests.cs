// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks irreversible high throughput reconstruction, with and without a region-of-interest shift.</summary>
public sealed class Jpeg2000HighThroughputIrreversibleTests
{
    /// <summary>The image edge in pixels.</summary>
    private const int Side = 16;

    /// <summary>The largest error the quantizer may introduce in eight-bit units.</summary>
    private const int Tolerance = 16;

    /// <summary>The RGN marker code.</summary>
    private const ushort RegionOfInterest = 0xFF5E;

    /// <summary>The region-of-interest shift used by the region cases.</summary>
    private const byte Shift = 3;

    /// <summary>The multiplier that spreads sample values.</summary>
    private const int Spread = 37;

    /// <summary>Decodes an irreversible stream into 32-bit and 64-bit planes within the quantizer tolerance.</summary>
    /// <param name="shifted">Whether a region-of-interest marker is present.</param>
    /// <param name="levels">The number of wavelet levels.</param>
    /// <param name="token">Cancels encoding and decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false, 0)]
    [Arguments(true, 0)]
    [Arguments(false, 1)]
    [Arguments(true, 1)]
    public async Task Decode_IrreversibleHighThroughput_StaysWithinTolerance(bool shifted, int levels, CancellationToken token)
    {
        var samples = new byte[Side * Side];
        for (var index = 0; index < samples.Length; index++)
        {
            samples[index] = (byte)(index * Spread);
        }

        var stream = Encode(samples, levels, token);
        if (shifted)
        {
            stream = Jpeg2000HeaderInput.AddMain(stream, RegionOfInterest, 0, 0, Shift);
        }

        var narrow = new int[samples.Length];
        var wide = new long[samples.Length];
        _ = Jpeg2000Decoder.DecodePlanar(stream, narrow, token);
        _ = Jpeg2000Decoder.DecodeWidePlanar(stream, wide, token);

        await Assert.That(WorstError(samples, narrow, wide)).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Finds the largest difference between the source and both decodes.</summary>
    /// <param name="samples">The source samples.</param>
    /// <param name="narrow">The 32-bit decode.</param>
    /// <param name="wide">The 64-bit decode.</param>
    /// <returns>The largest absolute difference.</returns>
    private static long WorstError(byte[] samples, int[] narrow, long[] wide)
    {
        var worst = 0L;
        for (var index = 0; index < samples.Length; index++)
        {
            worst = Math.Max(worst, Math.Abs(narrow[index] - samples[index]));
            worst = Math.Max(worst, Math.Abs(wide[index] - samples[index]));
        }

        return worst;
    }

    /// <summary>Encodes grayscale samples with the irreversible high throughput coder.</summary>
    /// <param name="samples">The source samples.</param>
    /// <param name="levels">The number of wavelet levels.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The codestream.</returns>
    private static byte[] Encode(byte[] samples, int levels, CancellationToken token)
    {
        var writer = new ArrayBufferWriter<byte>();
        var options = Jpeg2000EncodingOptions.Default with { HighThroughput = true, DecompositionLevels = levels, QuantizationStep = 1F };
        Jpeg2000Encoder.EncodePackedCodestream(samples, new(new(Side, Side), 1, Jpeg2000SamplePrecision.ByteBits), options, writer, token);
        return writer.WrittenSpan.ToArray();
    }
}
