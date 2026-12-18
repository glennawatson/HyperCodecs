// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>The canonical Huffman codes of one bit length.</summary>
/// <param name="First">The inclusive lower bound.</param>
/// <param name="End">The exclusive upper bound.</param>
/// <param name="Offset">The offset to add to a code to find its symbol index.</param>
internal readonly record struct JpegHuffmanRange(int First, int End, int Offset);
