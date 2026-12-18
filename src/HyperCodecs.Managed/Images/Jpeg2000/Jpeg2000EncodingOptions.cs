// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Controls the JPEG 2000 transform and packet layout.</summary>
/// <param name="DecompositionLevels">The number of dyadic decompositions, from zero through 32.</param>
/// <param name="TileSize">The nominal tile dimensions; edge tiles are clipped to the image.</param>
/// <param name="PrecinctSize">The power-of-two precinct dimensions in each resolution, or an empty size for the Part 1 default.</param>
/// <param name="QualityLayers">The positive number of quality layers. Each layer adds a share of each code-block's significant planes.</param>
/// <param name="QuantizationStep">Zero selects reversible 5/3. A step from 1/8 to 256 selects irreversible 9/7 and scalar expounded quantization.</param>
[DebuggerDisplay("Tile {TileSize}, precinct {PrecinctSize}, {DecompositionLevels} levels, {QualityLayers} layers, step {QuantizationStep}")]
public readonly record struct Jpeg2000EncodingOptions(
    int DecompositionLevels,
    ImageSize TileSize,
    ImageSize PrecinctSize,
    ushort QualityLayers,
    float QuantizationStep)
{
    /// <summary>Gets the lossless one-layer layout with 64-by-64 tiles and default precincts.</summary>
    public static Jpeg2000EncodingOptions Default => new(0, new(Jpeg2000Encoder.TileSide, Jpeg2000Encoder.TileSide), default, 1, 0);

    /// <summary>Gets or initializes per-resolution precinct dimensions in order from the coarsest resolution, overriding the uniform size when nonempty.</summary>
    public ReadOnlyMemory<ImageSize> ResolutionPrecinctSizes { get; init; }

    /// <summary>Gets or initializes the irreversible step for each subband, in eight-bit units and QCD order. Requires a positive <see cref="QuantizationStep"/>.</summary>
    public ReadOnlyMemory<float> SubbandQuantizationSteps { get; init; }

    /// <summary>Gets or initializes CRG offsets in codestream component order, or empty to omit the marker.</summary>
    public ReadOnlyMemory<Jpeg2000ComponentRegistration> ComponentRegistrations { get; init; }

    /// <summary>Gets or initializes Annex K point transforms for a raw codestream or JPX. JP2 does not support them.</summary>
    public ReadOnlyMemory<Jpeg2000NonlinearTransformSegment> NonlinearTransforms { get; init; }

    /// <summary>Gets or initializes the SIZ precision of each component when mapping source samples through the forward point transforms. Leave empty to supply already transformed samples.</summary>
    public ReadOnlyMemory<Jpeg2000SamplePrecision> NonlinearCodedPrecisions { get; init; }

    /// <summary>Gets or initializes the order in which packets are written. Position-based orders use power-of-two component sampling.</summary>
    public Jpeg2000Progression Progression { get; init; }

    /// <summary>Gets or initializes the optional SOP and EPH packet markers.</summary>
    public Jpeg2000PacketMarkers PacketMarkers { get; init; }

    /// <summary>Gets or initializes whether to decorrelate the first three components, which must have the same bit depth and sample spacing.</summary>
    public bool ColorTransform { get; init; }

    /// <summary>Gets or initializes the code-block dimensions before precinct clipping, or an empty size for 64 by 64.</summary>
    public ImageSize CodeBlockSize { get; init; }

    /// <summary>Gets or initializes the code-block flags. Null selects continuous coding for one layer or independently reset and terminated passes for multiple layers.</summary>
    public Jpeg2000BlockStyle? BlockStyle { get; init; }

    /// <summary>Gets or initializes whether code-blocks use the high-throughput (HTJ2K) block coder of ITU-T Rec. T.814.</summary>
    /// <remarks>Each block becomes one cleanup pass in the first quality layer, and <see cref="BlockStyle"/> may only add <see cref="Jpeg2000BlockStyle.VerticalCausal"/>.</remarks>
    public bool HighThroughput { get; init; }

    /// <summary>Gets the explicit block dimensions or the default square.</summary>
    internal ImageSize EffectiveBlockSize => CodeBlockSize == default ? new(Jpeg2000Encoder.TileSide, Jpeg2000Encoder.TileSide) : CodeBlockSize;

    /// <summary>Gets the flags to write in COD and use for entropy coding.</summary>
    internal Jpeg2000BlockStyle EffectiveBlockStyle => HighThroughput
        ? Jpeg2000HighThroughputCoding.Style | (BlockStyle ?? Jpeg2000BlockStyle.None)
        : BlockStyle ?? (QualityLayers == 1
            ? Jpeg2000BlockStyle.None
            : Jpeg2000BlockStyle.ResetContexts | Jpeg2000BlockStyle.TerminateEachPass);
}
