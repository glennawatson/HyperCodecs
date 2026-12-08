// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The malformed page layouts checked by <see cref="Jbig2PageErrorTests"/>.</summary>
public enum Jbig2PageErrorScenario
{
    /// <summary>A second end-of-page marker after the page ended.</summary>
    SegmentAfterEnd = 0,

    /// <summary>Two page information segments for one page.</summary>
    DuplicatePage = 1,

    /// <summary>A page marker with no page information before it.</summary>
    MissingPageInformation = 2,

    /// <summary>A page information segment with the wrong length.</summary>
    PageInformationLength = 3,

    /// <summary>A page that is zero pixels wide.</summary>
    ZeroWidth = 4,

    /// <summary>A stripe marker on a page that is not striped.</summary>
    StripeWithoutStriping = 5,

    /// <summary>A stripe that ends beyond the page height.</summary>
    StripeBeyondPage = 6,

    /// <summary>A stripe marker whose payload is not four bytes.</summary>
    StripeLength = 7,

    /// <summary>A striped page of unknown height with no stripe.</summary>
    UnknownHeightWithoutStripe = 8,

    /// <summary>An extension segment with fewer than four bytes.</summary>
    ShortExtension = 9,

    /// <summary>An extension that a decoder must understand.</summary>
    RequiredExtension = 10,

    /// <summary>A reserved segment type associated with the page.</summary>
    ReservedPageSegment = 11,

    /// <summary>A refinement with no references and no page to refine, using too many references.</summary>
    RefinementReferences = 12,

    /// <summary>An intermediate refinement with no reference.</summary>
    IntermediateWithoutReference = 13,

    /// <summary>A refinement that refers to a missing intermediate region.</summary>
    MissingIntermediate = 14,

    /// <summary>Two intermediate regions with the same segment number.</summary>
    DuplicateIntermediate = 15,

    /// <summary>An intermediate region that is never refined.</summary>
    UnusedIntermediate = 16,
}
