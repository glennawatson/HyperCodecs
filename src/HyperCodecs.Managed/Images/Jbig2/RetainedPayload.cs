// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>The location of a complete segment payload in batch storage.</summary>
/// <param name="Block">The index of the retained block.</param>
/// <param name="Offset">The byte offset in the block.</param>
/// <param name="Length">The byte count, or zero for no segment.</param>
internal readonly record struct RetainedPayload(int Block, int Offset, int Length);
