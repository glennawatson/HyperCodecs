// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The free choices a Huffman test block makes.</summary>
/// <param name="ZeroBlockRun">The zero-block count written whenever the decoder reads one.</param>
/// <param name="CodesZeroFirst">Whether an empty block codes a zero first coefficient rather than ending at once.</param>
internal readonly record struct Vp6TestHuffmanChoices(int ZeroBlockRun, bool CodesZeroFirst);
