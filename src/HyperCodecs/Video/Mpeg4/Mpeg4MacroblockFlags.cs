// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>What a decoded macroblock was, kept for the direct prediction of the bidirectional pictures that follow it.</summary>
[Flags]
internal enum Mpeg4MacroblockFlags
{
    /// <summary>No flag.</summary>
    None = 0,

    /// <summary>The macroblock was intra coded.</summary>
    Intra = 1 << 0,

    /// <summary>The macroblock had a vector for each luminance block.</summary>
    FourVectors = 1 << 1,

    /// <summary>The macroblock was predicted by field.</summary>
    Field = 1 << 2,

    /// <summary>The macroblock was skipped with no global motion.</summary>
    Skipped = 1 << 3,
}
