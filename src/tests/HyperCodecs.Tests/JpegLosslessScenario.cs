// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The malformed lossless layouts checked by <see cref="JpegLosslessStreamTests"/>.</summary>
public enum JpegLosslessScenario
{
    /// <summary>A stream with no end-of-image marker.</summary>
    MissingEnd = 0,

    /// <summary>A start-of-image marker after the scan.</summary>
    ExtraStart = 1,

    /// <summary>A second frame header after the scan.</summary>
    ExtraFrame = 2,

    /// <summary>A colour frame whose scans cover only one component.</summary>
    IncompleteComponents = 3,

    /// <summary>An interleaved scan with more than ten samples per coded unit.</summary>
    TooManySamples = 4,

    /// <summary>A restart interval that does not end on a row boundary.</summary>
    PartialRowRestart = 5,

    /// <summary>A reconstructed sample larger than the frame precision allows.</summary>
    SampleAboveRange = 6,
}
