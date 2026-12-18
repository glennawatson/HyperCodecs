// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>The reference indices of the three neighbours that motion prediction looks at.</summary>
/// <param name="A">The neighbour to the left.</param>
/// <param name="B">The neighbour above.</param>
/// <param name="C">The neighbour above and to the right, or above and to the left when that is missing.</param>
internal readonly record struct H264ReferenceTriple(int A, int B, int C);
