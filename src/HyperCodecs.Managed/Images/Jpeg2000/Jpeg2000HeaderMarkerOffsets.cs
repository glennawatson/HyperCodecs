// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Locates the parameter marker payloads without copying their bytes.</summary>
/// <param name="Coding">The COD length-field position, or zero if absent.</param>
/// <param name="Quantization">The QCD length-field position, or zero if absent.</param>
/// <param name="ComponentOffset">The first tile COC, QCC or RGN marker position, or zero if absent.</param>
internal readonly record struct Jpeg2000HeaderMarkerOffsets(int Coding, int Quantization, int ComponentOffset)
{
    /// <summary>Gets the POC length-field position, or zero when absent.</summary>
    internal int Progression { get; init; }

    /// <summary>Gets the first NLT marker position, or zero when absent.</summary>
    internal int Nonlinearity { get; init; }

    /// <summary>Gets the first Annex J marker position, or zero when absent.</summary>
    internal int Decorrelation { get; init; }

    /// <summary>Gets whether the header has no overrides.</summary>
    internal bool IsEmpty => (Coding | Quantization | ComponentOffset) == 0;
}
