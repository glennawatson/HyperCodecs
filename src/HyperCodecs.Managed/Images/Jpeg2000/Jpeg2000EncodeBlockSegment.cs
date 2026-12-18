// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Identifies the bytes of a codeword segment, excluding its scratch header.</summary>
/// <param name="Offset">The position of the first arithmetic byte.</param>
/// <param name="Length">The segment's byte count.</param>
internal readonly record struct Jpeg2000EncodeBlockSegment(int Offset, int Length);
