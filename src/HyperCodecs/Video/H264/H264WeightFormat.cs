// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>How the weights of a slice are coded.</summary>
/// <param name="LumaDenominator">The log2 of the denominator of the luma weights.</param>
/// <param name="ChromaDenominator">The log2 of the denominator of the chroma weights.</param>
/// <param name="ChromaArrayType">The type of colour array.</param>
internal readonly record struct H264WeightFormat(int LumaDenominator, int ChromaDenominator, int ChromaArrayType);
