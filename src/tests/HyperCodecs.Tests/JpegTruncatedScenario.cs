// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The places a scan is cut by <see cref="JpegTruncatedScanTests"/>.</summary>
public enum JpegTruncatedScenario
{
    /// <summary>A scan header with no entropy bytes.</summary>
    NoEntropy = 0,

    /// <summary>An average symbol with fewer magnitude bits than its category needs.</summary>
    CutAverageMagnitude = 1,

    /// <summary>An average value followed by too few bits for a detail symbol.</summary>
    CutDetailSymbol = 2,

    /// <summary>A restart interval whose marker is missing at the end of input.</summary>
    MissingRestart = 3,

    /// <summary>A progressive refinement scan with no entropy bytes.</summary>
    NoRefinement = 4,

    /// <summary>A refinement symbol cut before its sign bit.</summary>
    CutRefinementSign = 5,

    /// <summary>A refinement symbol cut while correction bits for earlier values are read.</summary>
    CutRefinedRun = 6,

    /// <summary>An end-of-band run cut while correction bits are read.</summary>
    CutEndRun = 7,
}
