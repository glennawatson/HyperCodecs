// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>The current state of each of the three interleaved sequence alphabets.</summary>
/// <param name="LiteralLength">The current literal length state.</param>
/// <param name="Offset">The current match offset state.</param>
/// <param name="MatchLength">The current match length state.</param>
internal readonly record struct ZstandardSequenceStates(int LiteralLength, int Offset, int MatchLength);
