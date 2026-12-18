// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Where a Huffman coefficient reader is within a block.</summary>
/// <param name="Code">The Huffman code for the next token.</param>
/// <param name="Index">The coded index.</param>
/// <param name="RunSlot">The zero-block run slot for the index and plane type.</param>
internal readonly record struct Vp6HuffmanPosition(Vp6HuffmanTree Code, int Index, int RunSlot);
