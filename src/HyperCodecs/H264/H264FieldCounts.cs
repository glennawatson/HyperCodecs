// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The picture order counts of the two fields of a frame.</summary>
/// <param name="Top">The top field's count.</param>
/// <param name="Bottom">The bottom field's count.</param>
internal readonly record struct H264FieldCounts(int Top, int Bottom);
