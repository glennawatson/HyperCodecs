// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Compression.Zstandard;

/// <summary>A literal copy followed by a match into the decoded frame history.</summary>
/// <param name="LiteralLength">The number of fresh literal bytes.</param>
/// <param name="MatchLength">The number of bytes to repeat from the prior output.</param>
/// <param name="OffsetValue">An encoded match offset or repeat selector.</param>
internal readonly record struct ZstandardSequence(int LiteralLength, int MatchLength, uint OffsetValue);
