// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The fields that precede the arithmetic bitmap for a Huffman refinement (T.88 §6.4.11).</summary>
/// <param name="Width">The symbol width delta table.</param>
/// <param name="Height">The symbol height delta table.</param>
/// <param name="X">The horizontal reference offset table.</param>
/// <param name="Y">The vertical reference offset table.</param>
/// <param name="Size">The arithmetic payload length table.</param>
internal readonly record struct HuffmanRefinementTables(HuffmanTable Width, HuffmanTable Height, HuffmanTable X, HuffmanTable Y, HuffmanTable Size);
