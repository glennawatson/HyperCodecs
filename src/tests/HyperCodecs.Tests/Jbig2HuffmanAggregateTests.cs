// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jbig2;

namespace HyperCodecs.Tests;

/// <summary>Checks refined and composite symbols defined in a Huffman dictionary.</summary>
public sealed class Jbig2HuffmanAggregateTests
{
    /// <summary>The second dictionary's segment number.</summary>
    private const uint AggregateSegment = 5;

    /// <summary>Checks single refinement, nested refinement and direct reuse in the same dictionary.</summary>
    /// <param name="count">The number of symbols placed in the composite.</param>
    /// <param name="compact">Whether to use the compact refinement template.</param>
    /// <param name="custom">Whether to use a custom instance count table.</param>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>The exact packed raster assertion.</returns>
    [Test]
    [Arguments(2, false, false)]
    [Arguments(3, true, false)]
    [Arguments(8, false, true)]
    [Arguments(13, true, true)]
    [Arguments(513, true, false)]
    public async Task Decode_AggregatedDictionary_MatchesIndependentRaster(int count, bool compact, bool custom, CancellationToken token)
    {
        var input = Jbig2HuffmanAggregateInput.Build(new(count, compact, custom, 0), token);
        await Assert.That(Matches(input, token)).IsTrue();
    }

    /// <summary>Exports an imported composite when the aggregate dictionary defines no new symbols.</summary>
    /// <param name="reexports">The length of the chain of re-exporting dictionaries.</param>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    /// <returns>The exact packed raster assertion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(3)]
    [Arguments(12)]
    public async Task Decode_DictionaryOnlyReexportsComposite_PreservesTheOriginalSymbol(int reexports, CancellationToken token)
    {
        const int Instances = 3;
        var options = new Jbig2HuffmanAggregateInputOptions(Instances, true, false, 0) { Reexports = reexports };
        await Assert.That(Matches(Jbig2HuffmanAggregateInput.Build(options, token), token)).IsTrue();
    }

    /// <summary>Rejects invalid dictionary framing and attempts to read an unfinished symbol.</summary>
    /// <param name="defect">The malformed field to insert.</param>
    /// <param name="token">Cancels assembly and decoding.</param>
    /// <returns>The invalid dictionary assertion.</returns>
    [Test]
    [Arguments((int)Jbig2HuffmanAggregateInput.InputDefect.EmptyClass)]
    [Arguments((int)Jbig2HuffmanAggregateInput.InputDefect.ZeroInstances)]
    [Arguments((int)Jbig2HuffmanAggregateInput.InputDefect.SingleSelfReference)]
    [Arguments((int)Jbig2HuffmanAggregateInput.InputDefect.CompositeSelfReference)]
    [Arguments((int)Jbig2HuffmanAggregateInput.InputDefect.ExtraWidth)]
    public async Task Decode_AggregationFramingIsInvalid_RejectsDictionary(int defect, CancellationToken token)
    {
        const int Instances = 3;
        var options = new Jbig2HuffmanAggregateInputOptions(Instances, true, false, 0) { Defect = (Jbig2HuffmanAggregateInput.InputDefect)defect };
        var input = Jbig2HuffmanAggregateInput.Build(options, token);
        await Assert.That(() => Matches(input, token)).Throws<InvalidDataException>();
    }

    /// <summary>Exercises generated raster layouts and both refinement templates with shared contexts.</summary>
    /// <param name="token">Cancels fixture generation and decoding.</param>
    [Test]
    public void Decode_GeneratedAggregates_MatchPackedPixels(CancellationToken token)
    {
        const int Cases = 100;
        const int MinimumInstances = 2;
        const int LargestCount = 15;
        const int LargestSeed = 127;
        Gen.Select(
                Gen.Int[MinimumInstances, LargestCount],
                Gen.Bool,
                Gen.Bool,
                Gen.Int[0, LargestSeed],
                static (count, compact, custom, seed) => new Jbig2HuffmanAggregateInputOptions(count, compact, custom, seed))
            .Sample(options => Matches(Jbig2HuffmanAggregateInput.Build(options, token), token), iter: Cases, threads: 1);
    }

    /// <summary>Distinguishes reserved bits, missing user tables and imported contexts.</summary>
    /// <param name="flags">The unsigned dictionary flags.</param>
    /// <param name="token">Cancels assembly and decoding.</param>
    /// <returns>The flag validation assertion.</returns>
    [Test]
    [Arguments(0x9003)]
    [Arguments(0x1403)]
    [Arguments(0x1083)]
    [Arguments(0x1103)]
    public async Task Decode_InvalidAggregateFlags_RejectsDictionary(int flags, CancellationToken token)
    {
        const int Instances = 3;
        var input = Jbig2HuffmanAggregateInput.Build(new(Instances, true, false, 0), token);
        var segments = new Jbig2SegmentReader(input.Page, true, token);
        while (segments.TryRead(out var segment, token))
        {
            if (segment.Type == SegmentPayloads.SymbolDictionary && segment.Number == AggregateSegment)
            {
                System.Buffers.Binary.BinaryPrimitives.WriteUInt16BigEndian(input.Page.AsSpan(segment.DataOffset), (ushort)flags);
            }
        }

        await Assert.That(() => Matches(input, token)).Throws<InvalidDataException>();
    }

    /// <summary>Compares the decoded PDF samples with the independently drawn raster.</summary>
    /// <param name="input">The compressed page and expected samples.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>Whether every packed sample matches.</returns>
    private static bool Matches(Jbig2HuffmanRefinementFixture input, CancellationToken token)
    {
        var output = new byte[input.Pixels.Length];
        Jbig2Images.DecodeEmbeddedBilevel(input.Page, [], input.Size, output, token);
        return output.AsSpan().SequenceEqual(input.Pixels);
    }
}
