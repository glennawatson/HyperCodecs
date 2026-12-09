// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>How a hand-made coefficient event is coded.</summary>
internal enum Mpeg4TestEventKind
{
    /// <summary>A listed event followed by its sign.</summary>
    Plain = 0,

    /// <summary>An escape, a zero bit and a listed event whose level is raised by the largest level of its run.</summary>
    FirstEscape = 1,

    /// <summary>An escape, two bits and a listed event whose run is raised by the largest run of its level.</summary>
    SecondEscape = 2,

    /// <summary>An escape, two bits and a last flag, run and level written out.</summary>
    ThirdEscape = 3,

    /// <summary>The escape of the reversible codes.</summary>
    ReversibleEscape = 4,
}
