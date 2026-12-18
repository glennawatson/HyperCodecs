// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>A nonempty packet contribution to a codeword segment.</summary>
/// <param name="Offset">The byte offset in the backing source.</param>
/// <param name="Length">The contributed byte count.</param>
/// <param name="Segment">The zero-based pass at which the segment begins.</param>
/// <param name="Next">The next contribution for this code-block, indexed from one.</param>
internal readonly record struct Jpeg2000BlockSegmentsPiece(int Offset, int Length, int Segment, int Next);
