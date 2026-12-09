// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Av1;

/// <summary>Sequence tools that control the presence of frame or block syntax.</summary>
[Flags]
internal enum Av1VideoTools
{
    /// <summary>No optional tools.</summary>
    None = 0,

    /// <summary>Recursive filtering of intra predictor samples.</summary>
    FilterIntra = 1 << 0,

    /// <summary>Inter-intra compound prediction.</summary>
    InterIntra = 1 << 1,

    /// <summary>Frame-local warped motion.</summary>
    WarpedMotion = 1 << 2,

    /// <summary>Prediction from reference motion fields.</summary>
    ReferenceMotion = 1 << 3,

    /// <summary>Separate horizontal and vertical interpolation filters.</summary>
    DualFilter = 1 << 4,

    /// <summary>Frame super-resolution.</summary>
    SuperResolution = 1 << 5,

    /// <summary>Constrained directional enhancement filter.</summary>
    ConstrainedDirectionalEnhancementFilter = 1 << 6,

    /// <summary>Loop restoration.</summary>
    Restoration = 1 << 7,
}
