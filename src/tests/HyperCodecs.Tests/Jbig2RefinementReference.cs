// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Selects what a refinement test segment refines.</summary>
public enum Jbig2RefinementReference
{
    /// <summary>An intermediate generic region.</summary>
    Intermediate = 0,

    /// <summary>The page, which already holds an immediate generic region.</summary>
    LivePage = 1,

    /// <summary>An intermediate refinement of an intermediate generic region.</summary>
    Chained = 2,
}
