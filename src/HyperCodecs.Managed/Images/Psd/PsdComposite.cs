// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Psd;

/// <summary>The saved composite and metadata needed to interpret its planes.</summary>
/// <param name="Header">The image layout.</param>
/// <param name="Data">Compressed or raw scanline data after the compression field.</param>
/// <param name="Palette">The indexed palette, if present.</param>
/// <param name="Compression">The composite compression method.</param>
/// <param name="HasAlpha">Whether the first extra plane is alpha.</param>
/// <param name="WhiteMatte">Whether to reverse white matting of colour planes.</param>
/// <param name="TransparentIndex">The transparent palette index, or -1.</param>
internal readonly record struct PsdComposite(
    PsdHeader Header,
    ReadOnlyMemory<byte> Data,
    ReadOnlyMemory<byte> Palette,
    PsdCompression Compression,
    bool HasAlpha,
    bool WhiteMatte,
    int TransparentIndex)
{
    /// <summary>Gets the count of planes required to render the composite.</summary>
    internal int UsedChannels => Header.ColorChannels + (HasAlpha ? 1 : 0);

    /// <summary>Gets whether each float row consists of four separate byte planes.</summary>
    internal bool Shuffled => Compression == PsdCompression.ZipPrediction && Header.Depth == PsdHeader.FloatDepth;
}
