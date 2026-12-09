// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The prediction weight table a test writes into a slice header.</summary>
/// <param name="LumaDenominator">The log2 of the luma weight denominator.</param>
/// <param name="ChromaDenominator">The log2 of the chroma weight denominator.</param>
/// <param name="List0">The weights of the references of list 0, in order.</param>
/// <param name="List1">The weights of the references of list 1, in order.</param>
internal sealed record H264TestWeightTable(int LumaDenominator, int ChromaDenominator, H264TestWeight[] List0, H264TestWeight[] List1);
