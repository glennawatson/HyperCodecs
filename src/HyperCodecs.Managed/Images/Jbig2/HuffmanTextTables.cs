// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The tables used by a Huffman text region.</summary>
/// <param name="First">The first primary-axis coordinate delta in a strip.</param>
/// <param name="Next">The subsequent primary-axis delta or strip end.</param>
/// <param name="Strip">The secondary-axis strip delta.</param>
/// <param name="Refinement">The optional symbol refinement tables.</param>
internal readonly record struct HuffmanTextTables(HuffmanTable First, HuffmanTable Next, HuffmanTable Strip, HuffmanRefinementTables? Refinement);
