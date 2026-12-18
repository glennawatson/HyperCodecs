// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>The samples of one whole coded VP6 picture: every macroblock, before any cropping or flipping.</summary>
internal sealed class Vp6Planes
{
    /// <summary>Initializes a new instance of the <see cref="Vp6Planes"/> class.</summary>
    /// <param name="macroblockColumns">The width in macroblocks.</param>
    /// <param name="macroblockRows">The height in macroblocks.</param>
    /// <param name="hasChroma">Whether to hold chroma planes; an alpha stream has only one plane.</param>
    internal Vp6Planes(int macroblockColumns, int macroblockRows, bool hasChroma)
    {
        LumaWidth = macroblockColumns * Vp6Geometry.MacroblockSize;
        LumaHeight = macroblockRows * Vp6Geometry.MacroblockSize;
        ChromaWidth = LumaWidth >> 1;
        ChromaHeight = LumaHeight >> 1;
        Luma = new byte[LumaWidth * LumaHeight];
        ChromaBlue = hasChroma ? new byte[ChromaWidth * ChromaHeight] : [];
        ChromaRed = hasChroma ? new byte[ChromaWidth * ChromaHeight] : [];
    }

    /// <summary>Gets the luma width, which is also its row stride.</summary>
    internal int LumaWidth { get; }

    /// <summary>Gets the luma height.</summary>
    internal int LumaHeight { get; }

    /// <summary>Gets the chroma width, which is also its row stride.</summary>
    internal int ChromaWidth { get; }

    /// <summary>Gets the chroma height.</summary>
    internal int ChromaHeight { get; }

    /// <summary>Gets the luma, or alpha, samples.</summary>
    internal byte[] Luma { get; }

    /// <summary>Gets the blue-difference samples, or an empty array for an alpha stream.</summary>
    internal byte[] ChromaBlue { get; }

    /// <summary>Gets the red-difference samples, or an empty array for an alpha stream.</summary>
    internal byte[] ChromaRed { get; }

    /// <summary>Gets a plane by its index.</summary>
    /// <param name="plane">Zero for luma, one for Cb, two for Cr.</param>
    /// <returns>The samples.</returns>
    internal byte[] Plane(int plane) => plane switch
    {
        0 => Luma,
        1 => ChromaBlue,
        _ => ChromaRed,
    };
}
