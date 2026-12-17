// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>The quantiser settings of a picture parameter set.</summary>
/// <param name="InitialQuantiser">The quantiser slices start from, 26 plus the coded offset.</param>
/// <param name="CodingUnitQuantiserDeltaEnabled">Whether coding units may change the quantiser.</param>
/// <param name="DifferenceCodingUnitQuantiserDeltaDepth">How many levels below the coding tree block the quantiser may change.</param>
/// <param name="ChromaBlueQuantiserOffset">The offset of the Cb quantiser from the luma quantiser.</param>
/// <param name="ChromaRedQuantiserOffset">The offset of the Cr quantiser from the luma quantiser.</param>
[DebuggerDisplay("H265PictureParameterSetQuantization: {InitialQuantiser}, {CodingUnitQuantiserDeltaEnabled}")]
public readonly record struct H265PictureParameterSetQuantization(
    int InitialQuantiser,
    bool CodingUnitQuantiserDeltaEnabled,
    int DifferenceCodingUnitQuantiserDeltaDepth,
    int ChromaBlueQuantiserOffset,
    int ChromaRedQuantiserOffset);
