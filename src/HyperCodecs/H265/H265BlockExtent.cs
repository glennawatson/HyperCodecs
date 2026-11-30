// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>The part of a coefficient block that can hold non-zero values.</summary>
/// <param name="LastColumn">The index of the last column with a non-zero coefficient.</param>
/// <param name="LastRow">The index of the last row with a non-zero coefficient.</param>
internal readonly record struct H265BlockExtent(int LastColumn, int LastRow);
