// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The main-header defaults shared across tiles.</summary>
/// <param name="FirstTile">The position of the first SOT marker.</param>
/// <param name="QuantizationOffset">The first byte of the QCD payload.</param>
/// <param name="QuantizationLength">The length of QCD's payload.</param>
/// <param name="Coding">The default tile coding parameters.</param>
/// <param name="ComponentQuantization">The effective per-component quantization markers.</param>
/// <param name="RegionShifts">The per-component Maxshift settings.</param>
internal readonly record struct Jpeg2000HeaderMain(
    int FirstTile,
    int QuantizationOffset,
    int QuantizationLength,
    Jpeg2000HeaderCoding Coding,
    Jpeg2000ComponentOffsets ComponentQuantization,
    Jpeg2000RegionShifts RegionShifts)
{
    /// <summary>Gets the validated Part 15 capabilities when the codestream signals high throughput coding.</summary>
    internal ushort? HighThroughputCapabilities { get; init; }

    /// <summary>Gets the active COC marker offsets.</summary>
    internal Jpeg2000ComponentOffsets ComponentCoding { get; init; }

    /// <summary>Gets whether component-specific markers use two-byte channel indices.</summary>
    internal bool ExtendedComponentIndices { get; init; }

    /// <summary>Gets the first PPM marker position, or zero for a codestream with no PPM.</summary>
    internal int PackedPackets { get; init; }

    /// <summary>Gets the main-header POC length-field position, or zero when absent.</summary>
    internal int Progression { get; init; }
}
