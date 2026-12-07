// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures packet-layer overhead around a two-coefficient HT code-block.</summary>
public class Jpeg2000HtPacketBenchmarks
{
    /// <summary>The significant planes available to the replacing set.</summary>
    private const int Depth = 3;

    /// <summary>The number of refinement passes per full HT set.</summary>
    private const int Refinements = 2;

    /// <summary>The caller-owned native sample plane.</summary>
    private readonly int[] _samples = new int[Jpeg2000HtLayerInput.Width];

    /// <summary>The placeholders and cleanup share one length field.</summary>
    private byte[] _joined = [];

    /// <summary>The placeholders end in a different packet from the first cleanup.</summary>
    private byte[] _separate = [];

    /// <summary>Packet data with a second cleanup and a trailing empty set.</summary>
    private byte[] _replacing = [];

    /// <summary>Builds distinct packet shapes and verifies that all use the managed HT decoder.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int PlaceholderPasses = Jpeg2000HtCoding.PassesPerSet * Refinements;
        byte[] positive = [0, 0x62, 0];
        byte[] negative = [1, 0x62, 0];
        _joined = Jpeg2000HtLayerInput.CreateLayered([new([new(PlaceholderPasses + 1, positive)])], Depth, false);
        _separate = Jpeg2000HtLayerInput.CreateLayered([new([new(PlaceholderPasses, [])]), new([new(1, positive)])], Depth, false);
        _replacing = Jpeg2000HtLayerInput.CreateLayered(
            [new([new(1, positive), new(Refinements, [])]), new([new(1, negative), new(Refinements, [0x03]), new(1, [])])],
            Depth,
            true);
        _ = DecodeJoinedPlaceholders();
        _ = DecodeSeparatePlaceholders();
        _ = DecodeReplacingHtSet();
    }

    /// <summary>Decodes a single-layer HT stream with leading placeholders and a real cleanup.</summary>
    /// <returns>The first decoded sample.</returns>
    [Benchmark]
    public int DecodeJoinedPlaceholders() => Decode(_joined);

    /// <summary>Decodes two quality layers, the first of which contains only placeholders.</summary>
    /// <returns>The first decoded sample.</returns>
    [Benchmark]
    public int DecodeSeparatePlaceholders() => Decode(_separate);

    /// <summary>Decodes two real sets followed by an empty set, keeping the most recent real set.</summary>
    /// <returns>The first decoded sample.</returns>
    [Benchmark]
    public int DecodeReplacingHtSet() => Decode(_replacing);

    /// <summary>Decodes a complete image into the reused destination without colour conversion.</summary>
    /// <param name="source">The selected JPEG 2000 packet shape.</param>
    /// <returns>The first decoded sample, keeping output observable.</returns>
    private int Decode(byte[] source)
    {
        _ = Jpeg2000Decoder.DecodePlanar(source, _samples, CancellationToken.None);
        return _samples[0];
    }
}
