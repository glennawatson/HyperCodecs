// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Tests;

/// <summary>Decodes FFV1 pictures with a configuration that has several contexts, its own transitions and its own initial states.</summary>
public sealed partial class Ffv1DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed of the quantization tests.</summary>
    private const string QuantizationSeed = "0zUJ3Hq9sTn4";

    /// <summary>The number of quantization examples.</summary>
    private const int QuantizationCases = 600;

    /// <summary>The coder with its own probability transitions.</summary>
    private const int CustomCoder = 2;

    /// <summary>The coder that uses Golomb-Rice codes.</summary>
    private const int RiceCoder = 0;

    /// <summary>The coder that uses the range coder.</summary>
    private const int RangeCoder = 1;

    /// <summary>The shift that picks the configuration variant from a seed.</summary>
    private const int VariantShift = 24;

    /// <summary>The mask of the configuration variant.</summary>
    private const int VariantMask = 3;

    /// <summary>The variant with its own transitions.</summary>
    private const int OwnTransitions = 1;

    /// <summary>The variant with its own initial states.</summary>
    private const int OwnInitialStates = 2;

    /// <summary>The distance an initial state may be from the default one.</summary>
    private const int StateSpread = 40;

    /// <summary>The runs that make three values in each table: two runs of one entry, then the rest.</summary>
    private static readonly int[] ThreeValueRuns = [1, 1, (Ffv1RangeStates.StateCount / Either) - Either];

    /// <summary>Checks that a configuration with several contexts decodes to a whole frame or a format error, and sometimes to a whole frame.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SeveralContexts_GivesAWholeFrameOrAFormatError()
    {
        var whole = 0;
        Gen.Int[0, int.MaxValue].Sample(
            seed =>
            {
                var clip = Encode(seed, format => Configure(format, seed));
                using var decoder = Required.Value(VideoDecoders.Create(clip.Track));
                var outcome = DecodePacket(decoder, clip.Packet.Data.ToArray());
                whole += outcome == Outcome.Whole ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: QuantizationSeed,
            iter: QuantizationCases,
            threads: 1);
        await Assert.That(whole).IsGreaterThan(0);
    }

    /// <summary>Writes a configuration record for a format, with several contexts and a variant that the seed picks.</summary>
    /// <param name="format">The picture format.</param>
    /// <param name="seed">The seed that picks the variant.</param>
    /// <returns>The record.</returns>
    private static byte[] Configure(Ffv1Format format, int seed)
    {
        var variant = (seed >> VariantShift) & VariantMask;
        var grid = Ffv1SliceGrid.Create(format);
        var rangeCoder = (variant & OwnTransitions) != 0 ? CustomCoder : RangeCoder;
        var fields = new Ffv1TestConfiguration
        {
            Coder = format.Coding == Ffv1Coding.GolombRice ? RiceCoder : rangeCoder,
            Depth = format.BitsPerSample,
            Chroma = format.PixelFormat == Ffv1PixelFormat.LumaChroma444,
            Columns = grid.Columns,
            Rows = grid.Rows,
            Runs = ThreeValueRuns,
        };
        if ((variant & OwnInitialStates) == 0)
        {
            return fields.Build();
        }

        var contexts = Ffv1ConfigurationReader.Read(fields.Build(), format.Width, format.Height).Quantizers[0].ContextCount;
        var random = new SeededRandom(seed);
        var changes = new int[contexts * Ffv1RangeStates.SymbolContexts];
        var values = new int[changes.Length];
        for (var index = 0; index < changes.Length; index++)
        {
            var previous = index < Ffv1RangeStates.SymbolContexts ? Ffv1RangeStates.Initial : values[index - Ffv1RangeStates.SymbolContexts];
            values[index] = Ffv1RangeStates.Initial - StateSpread + random.Next((StateSpread * Either) + 1);
            changes[index] = values[index] - previous;
        }

        return (fields with { InitialStates = [changes] }).Build();
    }
}
