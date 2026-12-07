// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Reports whether an embedded JBIG2 batch used globals and whether its pixels changed.</summary>
public enum Jbig2BilevelEncoding
{
    /// <summary>The pages are lossless and do not need a globals stream.</summary>
    Independent = 0,

    /// <summary>The batch uses a globals stream and preserves every visible pixel.</summary>
    SharedLossless = 1,

    /// <summary>The batch uses a globals stream and changes pixels on at least one page.</summary>
    SharedLossy = 2,
}
