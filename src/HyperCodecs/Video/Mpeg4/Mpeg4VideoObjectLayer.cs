// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The parameters of a video object layer header (ISO/IEC 14496-2 section 6.2.3) that the picture decoder needs.</summary>
/// <param name="ObjectType">The video object type indication; 1 is Simple and 17 is Advanced Simple.</param>
/// <param name="Width">The width in luminance samples.</param>
/// <param name="Height">The height in luminance samples.</param>
/// <param name="TimeResolution">The number of time increments in a second.</param>
/// <param name="TimeIncrementBits">The number of bits of a picture's time increment.</param>
/// <param name="IsProgressive">Whether the layer is progressive; otherwise pictures may code interlaced fields.</param>
/// <param name="QuarterPixel">Whether luminance motion vectors have quarter sample precision.</param>
/// <param name="Sprite">The global motion compensation settings.</param>
/// <param name="IntraMatrix">The intra quantisation matrix in raster order, or an empty array for H.263 quantisation.</param>
/// <param name="InterMatrix">The inter quantisation matrix in raster order, or an empty array for H.263 quantisation.</param>
/// <param name="ResynchronisationMarkersDisabled">Whether the layer omits resynchronisation markers.</param>
/// <param name="DataPartitioning">Whether predicted pictures split their macroblock data into partitions.</param>
/// <param name="ReversibleCodes">Whether partitioned texture uses reversible variable-length codes.</param>
/// <param name="LowDelay">Whether pictures are decoded in display order.</param>
/// <param name="HasControlParameters">Whether the header coded the low delay flag.</param>
/// <param name="QuantiserBits">The number of bits of a picture's quantiser.</param>
/// <param name="Complexity">The complexity estimation bits in each picture header.</param>
internal sealed record Mpeg4VideoObjectLayer(
    int ObjectType,
    int Width,
    int Height,
    int TimeResolution,
    int TimeIncrementBits,
    bool IsProgressive,
    bool QuarterPixel,
    Mpeg4SpriteSettings Sprite,
    byte[] IntraMatrix,
    byte[] InterMatrix,
    bool ResynchronisationMarkersDisabled,
    bool DataPartitioning,
    bool ReversibleCodes,
    bool LowDelay,
    bool HasControlParameters,
    int QuantiserBits,
    Mpeg4ComplexityBits Complexity)
{
    /// <summary>The number of luminance samples across a macroblock.</summary>
    internal const int MacroblockSide = 16;

    /// <summary>Gets the number of macroblock columns.</summary>
    internal int MacroblockColumns => (Width + MacroblockSide - 1) / MacroblockSide;

    /// <summary>Gets the number of macroblock rows.</summary>
    internal int MacroblockRows => (Height + MacroblockSide - 1) / MacroblockSide;

    /// <summary>Gets a value indicating whether the layer quantises with matrices instead of the H.263 method.</summary>
    internal bool UsesMatrices => IntraMatrix.Length != 0;

    /// <summary>Tests whether two layers differ in a way that needs fresh buffers.</summary>
    /// <param name="other">The other layer.</param>
    /// <returns><see langword="true"/> when the picture size or the macroblock layout differs.</returns>
    internal bool HasDifferentSize(Mpeg4VideoObjectLayer other) => Width != other.Width || Height != other.Height;
}
