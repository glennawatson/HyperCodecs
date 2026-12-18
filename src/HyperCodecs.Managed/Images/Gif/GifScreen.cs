// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Gif;

/// <summary>The logical screen and the GIF stream immediately after its global colour table.</summary>
/// <param name="size">The dimensions of the logical screen.</param>
/// <param name="globalPalette">The shared colour table, when present.</param>
/// <param name="backgroundIndex">The index of the logical screen background colour.</param>
/// <param name="blocks">The stream cursor at the first rendering or extension block.</param>
internal readonly ref struct GifScreen(ImageSize size, ReadOnlySpan<byte> globalPalette, int backgroundIndex, GifBlocks blocks)
{
    /// <summary>Gets the dimensions of the logical screen.</summary>
    internal ImageSize Size { get; } = size;

    /// <summary>Gets the shared colour table, or an empty span if absent.</summary>
    internal ReadOnlySpan<byte> GlobalPalette { get; } = globalPalette;

    /// <summary>Gets the index of the logical screen background colour.</summary>
    internal int BackgroundIndex { get; } = backgroundIndex;

    /// <summary>Gets the stream cursor after the logical screen descriptor and global colour table.</summary>
    internal GifBlocks Blocks { get; } = blocks;
}
