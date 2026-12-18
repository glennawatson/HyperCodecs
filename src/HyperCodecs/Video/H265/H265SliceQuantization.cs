// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H265;

/// <summary>The quantiser settings of a slice.</summary>
/// <param name="SliceQuantiser">The quantiser the slice starts from.</param>
/// <param name="ChromaBlueQuantiserOffset">The slice's addition to the Cb quantiser offset.</param>
/// <param name="ChromaRedQuantiserOffset">The slice's addition to the Cr quantiser offset.</param>
/// <param name="CodingUnitChromaQuantiserOffsetEnabled">Whether coding units may pick a chroma quantiser offset.</param>
[DebuggerDisplay("H265SliceQuantization: {SliceQuantiser}, {ChromaBlueQuantiserOffset}")]
public readonly record struct H265SliceQuantization(int SliceQuantiser, int ChromaBlueQuantiserOffset, int ChromaRedQuantiserOffset, bool CodingUnitChromaQuantiserOffsetEnabled);
