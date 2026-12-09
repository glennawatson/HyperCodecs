// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The malformed generic region layouts checked by <see cref="Jbig2GenericRegionErrorTests"/>.</summary>
public enum Jbig2GenericScenario
{
    /// <summary>A payload shorter than the region header.</summary>
    ShortHeader = 0,

    /// <summary>A region that is zero pixels wide.</summary>
    ZeroWidth = 1,

    /// <summary>A region that is zero rows high with a known length.</summary>
    ZeroHeight = 2,

    /// <summary>A combination operator larger than replace.</summary>
    OperatorBeyondReplace = 3,

    /// <summary>A combination operator that the page does not allow.</summary>
    OperatorNotAllowed = 4,

    /// <summary>A doubly modified read region that also selects an arithmetic template.</summary>
    ModifiedModifiedReadTemplate = 5,

    /// <summary>A region of unknown length with no row count trailer.</summary>
    UnknownLengthWithoutTrailer = 6,

    /// <summary>A region with reserved flag bits.</summary>
    ReservedFlags = 7,
}
