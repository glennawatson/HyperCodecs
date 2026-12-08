// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The motion of a block for one reference list.</summary>
/// <param name="List">The reference list.</param>
/// <param name="Reference">The reference index.</param>
/// <param name="Vector">The luma motion vector.</param>
internal readonly record struct H264FullListMotion(int List, int Reference, H264FullVector Vector);
