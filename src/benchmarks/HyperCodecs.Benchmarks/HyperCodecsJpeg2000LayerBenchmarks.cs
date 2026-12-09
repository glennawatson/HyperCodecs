// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures codeword assembly, persistent inclusion trees, and sparse quality layers.</summary>
public class HyperCodecsJpeg2000LayerBenchmarks
{
    /// <summary>The released codestream providing the original codeword.</summary>
    private const string Fixture = "image-jpeg2000.j2k";

    /// <summary>A codeword split into two quality layers and tile-parts.</summary>
    private const string Refinement = "Refinement";

    /// <summary>A codeword split into layers following a long run of empty packets.</summary>
    private const string SparseLayers = "SparseLayers";

    /// <summary>A late contribution in a precinct with many unpopulated code-blocks.</summary>
    private const string LayeredTree = "LayeredTree";

    /// <summary>A single cleanup pass with the default code-block options.</summary>
    private const string Cleanup = "Cleanup";

    /// <summary>The same cleanup pass decoded using the style-aware packet and pass readers.</summary>
    private const string StyledCleanup = "StyledCleanup";

    /// <summary>The encoded image reused across invocations.</summary>
    private byte[] _encoded = [];

    /// <summary>The caller's writable output, reused across invocations.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the quality-layer layout to measure.</summary>
    [Params(Refinement, SparseLayers, LayeredTree, Cleanup, StyledCleanup)]
    public string Layout { get; set; } = Refinement;

    /// <summary>Builds the sample and reserves its destination.</summary>
    [GlobalSetup]
    public void Setup()
    {
        const int SparseDelay = 8_191;
        const int TreeLayer = 259;
        const int TreeWidth = 9;
        const int TreeHeight = 5;
        const Jpeg2000BlockStyle Style = Jpeg2000BlockStyle.All & ~Jpeg2000BlockStyle.SegmentationSymbols;
        var original = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", Fixture));
        _encoded = Layout switch
        {
            Cleanup => Jpeg2000LayerInput.BuildInitialPass(original, Jpeg2000BlockStyle.None, CancellationToken.None).Data,
            StyledCleanup => Jpeg2000LayerInput.BuildInitialPass(original, Style, CancellationToken.None).Data,
            LayeredTree => Jpeg2000MultiBlockInput.Build(original, new(TreeWidth, TreeHeight), TreeLayer, CancellationToken.None).Data,
            SparseLayers => Jpeg2000LayerInput.Build(
                original,
                new(SparseDelay, Jpeg2000Progression.PositionComponentResolutionLayer, UseTileParts: false, ZeroLengthFirst: false),
                CancellationToken.None).Data,
            _ => Jpeg2000LayerInput.Build(original, new(0, Jpeg2000Progression.LayerResolutionComponentPosition, UseTileParts: true, ZeroLengthFirst: false), CancellationToken.None).Data,
        };
        _pixels = new byte[ImageDecoders.GetSize(_encoded, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes the assembled quality-layer image.</summary>
    /// <returns>The image dimensions.</returns>
    [Benchmark]
    public ImageSize Decode() => ImageDecoders.Decode(_encoded, _pixels, CancellationToken.None);
}
