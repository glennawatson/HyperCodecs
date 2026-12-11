// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The outcome of decoding a damaged video packet.</summary>
internal enum MpegVideoFuzzOutcome
{
    /// <summary>Every frame was whole.</summary>
    Whole = 0,

    /// <summary>A format error was reported without returning a frame.</summary>
    Rejected = 1,

    /// <summary>A frame had the wrong plane sizes, or a frame was returned before a format error.</summary>
    Broken = 2,
}
