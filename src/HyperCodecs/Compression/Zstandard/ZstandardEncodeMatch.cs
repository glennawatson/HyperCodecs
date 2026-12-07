// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>A match found in a source block and the preceding stretch of literals.</summary>
/// <param name="LiteralStart">The first literal byte in the source block.</param>
/// <param name="LiteralLength">The number of bytes before the match.</param>
/// <param name="MatchLength">The number of matching earlier bytes.</param>
/// <param name="Distance">The distance back to those earlier bytes.</param>
internal readonly record struct ZstandardEncodeMatch(int LiteralStart, int LiteralLength, int MatchLength, int Distance);
