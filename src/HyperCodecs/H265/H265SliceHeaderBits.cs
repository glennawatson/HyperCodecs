// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>The widths of fixed size fields in a slice header.</summary>
internal static class H265SliceHeaderBits
{
    /// <summary>The bits of colour_plane_id.</summary>
    internal const int ColourPlane = 2;

    /// <summary>The bits in a byte.</summary>
    internal const int Byte = 8;
}
