// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Controls the tile decomposition and packet addresses.</summary>
/// <param name="Levels">The decomposition count.</param>
/// <param name="Components">The number of packed coefficient planes.</param>
/// <param name="Layers">The number of quality layers.</param>
/// <param name="Precincts">The COD precinct sizes.</param>
/// <param name="BlockSize">The nominal Part 1 code-block dimensions.</param>
/// <param name="Progression">The packet order signalled in COD.</param>
/// <param name="Markers">The SOP and EPH flags.</param>
/// <param name="Style">The Annex D block style flags.</param>
internal readonly record struct Jpeg2000EncodeTilePacketsPlan(
    int Levels,
    int Components,
    int Layers,
    Jpeg2000PrecinctSizes Precincts,
    ImageSize BlockSize,
    Jpeg2000Progression Progression,
    Jpeg2000PacketMarkers Markers,
    Jpeg2000BlockStyle Style)
{
    /// <summary>Gets whether packet positions must be retained to reorder them during serialization.</summary>
    internal bool TracksGroups => Progression > Jpeg2000Progression.ResolutionLayerComponentPosition
        || (Progression == Jpeg2000Progression.ResolutionLayerComponentPosition && Layers > 1 && Levels != 0);

    /// <summary>Resolves the validated encoding options into the tile packet settings.</summary>
    /// <param name="components">The number of component planes.</param>
    /// <param name="options">The validated encoder options.</param>
    /// <param name="precincts">The encoded COD precinct exponents.</param>
    /// <returns>The reusable tile packet settings.</returns>
    internal static Jpeg2000EncodeTilePacketsPlan Create(int components, in Jpeg2000EncodingOptions options, ReadOnlySpan<byte> precincts) =>
        new(
            options.DecompositionLevels,
            components,
            options.QualityLayers,
            Jpeg2000PrecinctSizes.Read(precincts, options.DecompositionLevels, !precincts.IsEmpty),
            options.EffectiveBlockSize,
            options.Progression,
            options.PacketMarkers,
            options.EffectiveBlockStyle);
}
