// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jbig2;

/// <summary>Identifies the separately adapted integer coders in the arithmetic stream.</summary>
internal enum IntegerContext
{
    /// <summary>The next symbol height.</summary>
    Height = 0,

    /// <summary>The next symbol width.</summary>
    Width = 1,

    /// <summary>The number of symbols in an export run.</summary>
    Export = 2,

    /// <summary>The number of instances in a symbol aggregation.</summary>
    Aggregate = 3,

    /// <summary>The text strip delta.</summary>
    Strip = 4,

    /// <summary>The first primary coordinate delta in a text strip.</summary>
    First = 5,

    /// <summary>The primary coordinate delta within a text strip.</summary>
    Next = 6,

    /// <summary>The secondary coordinate within a text strip.</summary>
    WithinStrip = 7,

    /// <summary>The instance refinement bit.</summary>
    Refined = 8,

    /// <summary>The refinement width delta.</summary>
    RefinedWidth = 9,

    /// <summary>The refinement height delta.</summary>
    RefinedHeight = 10,

    /// <summary>The reference horizontal origin delta.</summary>
    RefinedX = 11,

    /// <summary>The reference vertical origin delta.</summary>
    RefinedY = 12,
}
