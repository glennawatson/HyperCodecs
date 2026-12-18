// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Av1;

/// <summary>The AV1 uncompressed header's two-bit frame type.</summary>
internal enum Av1FrameKind
{
    /// <summary>An independently coded key frame.</summary>
    Key = 0,

    /// <summary>A frame predicted from an earlier decoded picture.</summary>
    Inter = 1,

    /// <summary>An intra picture with explicit reference refresh.</summary>
    IntraOnly = 2,

    /// <summary>An error-resilient switching picture.</summary>
    Switch = 3,
}
