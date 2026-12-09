// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>The fixed limits of the coding structure.</summary>
internal static class H265CodingLimits
{
    /// <summary>The base 2 logarithm of the largest coding tree block: 64 samples.</summary>
    internal const int MaximumCodingTreeBlockLog2 = 6;

    /// <summary>The base 2 logarithm of the largest transform block: 32 samples.</summary>
    internal const int MaximumTransformBlockLog2 = 5;

    /// <summary>The base 2 logarithm of the smallest transform block: 4 samples.</summary>
    internal const int MinimumTransformBlockLog2 = 2;
}
