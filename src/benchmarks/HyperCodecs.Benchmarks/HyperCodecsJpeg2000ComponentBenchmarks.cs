// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;
using HyperCodecs.Tests;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures identical coded magnitudes with default or component-specific quantization.</summary>
public class HyperCodecsJpeg2000ComponentBenchmarks
{
    /// <summary>The original grayscale codestream used for all components.</summary>
    private const string Fixture = "image-jpeg2000.j2k";

    /// <summary>Uses the resolution-first packet reader.</summary>
    private const string Linear = "Linear";

    /// <summary>Uses the position-ordered packet reader.</summary>
    private const string Position = "Position";

    /// <summary>Uses the two-layer packet reader.</summary>
    private const string Layered = "Layered";

    /// <summary>The codestream reused across invocations.</summary>
    private byte[] _encoded = [];

    /// <summary>The caller's packed pixel destination.</summary>
    private byte[] _pixels = [];

    /// <summary>Gets or sets the packet layout.</summary>
    [Params(Linear, Position, Layered)]
    public string Layout { get; set; } = Linear;

    /// <summary>Gets or sets whether the codestream includes component quantizers.</summary>
    [Params(false, true)]
    public bool ComponentOverrides { get; set; }

    /// <summary>Builds the sample and reserves the caller's packed pixel buffer.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var source = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures", Fixture));
        var progression = Layout == Position ? Jpeg2000Progression.PositionComponentResolutionLayer : Jpeg2000Progression.ResolutionLayerComponentPosition;
        var scope = ComponentOverrides ? Jpeg2000ComponentInput.Scope.TileDefault : Jpeg2000ComponentInput.Scope.Shared;
        _encoded = Jpeg2000ComponentInput.Build(source, new(progression, Layout == Layered, scope), CancellationToken.None).Data;
        _pixels = new byte[ImageDecoders.GetSize(_encoded, CancellationToken.None).RedGreenBlueAlphaByteCount];
    }

    /// <summary>Decodes the three components into a reused output buffer.</summary>
    /// <returns>The decoded dimensions.</returns>
    [Benchmark]
    public ImageSize Decode() => ImageDecoders.Decode(_encoded, _pixels, CancellationToken.None);
}
