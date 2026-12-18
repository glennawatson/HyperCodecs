// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Video.Vp8;

/// <summary>Padded VP8 frame geometry and its one-row reconstruction workspace.</summary>
/// <param name="MacroblockColumns">The number of 16-pixel columns.</param>
/// <param name="MacroblockRows">The number of 16-pixel rows.</param>
internal readonly record struct Vp8EncoderLayout(int MacroblockColumns, int MacroblockRows)
{
    /// <summary>The number of luma pixels along a macroblock edge.</summary>
    internal const int LumaEdge = Vp8Decode.MacroblockEdge;

    /// <summary>The number of chroma samples along a macroblock edge.</summary>
    internal const int ChromaEdge = LumaEdge >> 1;

    /// <summary>The number of subblocks along a luma macroblock edge.</summary>
    internal const int LumaContexts = LumaEdge / Vp8Coefficients.Edge;

    /// <summary>The number of subblocks along a chroma macroblock edge.</summary>
    internal const int ChromaContexts = ChromaEdge / Vp8Coefficients.Edge;

    /// <summary>The number of luma and chroma contexts in one direction at a macroblock boundary.</summary>
    internal const int ContextCount = LumaContexts + ChromaContexts + ChromaContexts;

    /// <summary>Gets the padded luma width in samples.</summary>
    internal int LumaStride => MacroblockColumns * LumaEdge;

    /// <summary>Gets the padded chroma width in samples.</summary>
    internal int ChromaStride => LumaStride >> 1;

    /// <summary>Gets the bytes for luma reconstruction, including one prediction row.</summary>
    internal int LumaLength => (LumaEdge + 1) * LumaStride;

    /// <summary>Gets the bytes for either chroma reconstruction, including one prediction row.</summary>
    internal int ChromaLength => (ChromaEdge + 1) * ChromaStride;

    /// <summary>Gets the bytes for the prediction context of the next macroblock row.</summary>
    internal int ContextLength => MacroblockColumns * ContextCount;

    /// <summary>Gets the total byte length of all reconstruction scratch.</summary>
    internal int ScratchLength => LumaLength + ChromaLength + ChromaLength + ContextLength;

    /// <summary>Rounds visible dimensions up to the number of whole macroblocks they need.</summary>
    /// <param name="width">The visible luma width.</param>
    /// <param name="height">The visible luma height.</param>
    /// <returns>The padded frame geometry.</returns>
    internal static Vp8EncoderLayout Create(int width, int height) =>
        new((width + LumaEdge - 1) / LumaEdge, (height + LumaEdge - 1) / LumaEdge);
}
