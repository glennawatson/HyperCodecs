// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The outcome of a deep-sample JPEG 2000 round trip.</summary>
public enum Jpeg2000HighThroughputWideResult
{
    /// <summary>The decoded samples equal the input.</summary>
    Lossless = 0,

    /// <summary>The decoded samples differ from the input.</summary>
    Mismatch = 1,

    /// <summary>The encoder rejected a coefficient beyond the declared magnitude planes.</summary>
    OutOfRange = 2,
}
