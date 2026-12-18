// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Gif;

/// <summary>Borrows the active colour table and image data sub-blocks (GIF89a sections 21 and 22).</summary>
internal readonly ref struct GifImageData
{
    /// <summary>Initializes a new instance of the <see cref="GifImageData"/> struct.</summary>
    /// <param name="blocks">The stream immediately after the image descriptor.</param>
    /// <param name="flags">The image descriptor flags.</param>
    internal GifImageData(GifBlocks blocks, byte flags)
    {
        LocalTable = blocks.ReadPalette(flags);
        MinimumWidth = GifLzw.ReadMinimumWidth(ref blocks);
        Blocks = blocks;
    }

    /// <summary>Gets the initial LZW literal width.</summary>
    internal int MinimumWidth { get; }

    /// <summary>Gets the stream at the first image data sub-block.</summary>
    internal GifBlocks Blocks { get; }

    /// <summary>Gets the local RGB colour table, or an empty span when none was provided.</summary>
    private ReadOnlySpan<byte> LocalTable { get; }

    /// <summary>Selects the local table when present, otherwise the global table.</summary>
    /// <param name="globalTable">The logical screen's RGB table.</param>
    /// <returns>The active RGB table, which can be empty.</returns>
    internal ReadOnlySpan<byte> GetTable(ReadOnlySpan<byte> globalTable) => LocalTable.IsEmpty ? globalTable : LocalTable;
}
