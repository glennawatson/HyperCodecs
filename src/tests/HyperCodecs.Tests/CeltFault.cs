// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a fault a test puts into a call that decodes a CELT frame.</summary>
public enum CeltFault
{
    /// <summary>The sample count is not one a CELT frame has.</summary>
    UnknownSize = 0,

    /// <summary>The frame is longer than the format allows.</summary>
    TooLong = 1,

    /// <summary>The output has room for fewer samples than the frame holds.</summary>
    OutputTooShort = 2,
}
