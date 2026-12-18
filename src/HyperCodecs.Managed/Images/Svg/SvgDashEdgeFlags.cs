// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>Identifies a subpath's boundary edges and any caps where the stroke ends.</summary>
[Flags]
internal enum SvgDashEdgeFlags
{
    /// <summary>No boundary or special cap.</summary>
    None = 0,

    /// <summary>The first edge in a new subpath.</summary>
    First = 1 << 0,

    /// <summary>The last edge in a subpath.</summary>
    Last = 1 << 1,

    /// <summary>A subpath that closes back onto its start.</summary>
    Closed = 1 << 2,

    /// <summary>The edge starts at a subpath boundary that does not join.</summary>
    CapStart = 1 << 3,

    /// <summary>The edge ends at a subpath boundary that does not join.</summary>
    CapEnd = 1 << 4,
}
