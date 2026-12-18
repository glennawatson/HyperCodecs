// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The selected tables for the numeric fields of a Huffman dictionary.</summary>
/// <param name="Height">The height class delta table.</param>
/// <param name="Width">The symbol width delta and end-of-class table.</param>
/// <param name="BitmapSize">The collective bitmap length table.</param>
/// <param name="Instances">The aggregate instance count table.</param>
internal readonly record struct HuffmanDictionaryTables(HuffmanTable Height, HuffmanTable Width, HuffmanTable BitmapSize, HuffmanTable Instances);
