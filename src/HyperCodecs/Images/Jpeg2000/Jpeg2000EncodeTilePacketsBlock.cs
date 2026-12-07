// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Tracks the staged contribution and persistent Lblock value of a code-block.</summary>
/// <param name="FirstSegment">The first codeword segment.</param>
/// <param name="Planes">The occupied magnitude planes.</param>
/// <param name="LengthBits">The current Lblock length.</param>
internal readonly record struct Jpeg2000EncodeTilePacketsBlock(int FirstSegment, int Planes, int LengthBits);
