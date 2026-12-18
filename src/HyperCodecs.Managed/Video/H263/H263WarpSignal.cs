// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The Annex P header flag and its parameters.</summary>
/// <param name="IsExplicit">Whether the header carries an explicit warp.</param>
/// <param name="Parameters">The explicit warp or default for implicit resizing.</param>
internal readonly record struct H263WarpSignal(bool IsExplicit, H263ReferenceWarp Parameters);
