// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Dds;

/// <summary>Locates mip levels laid out largest first as described in the DDS texture layout guide.</summary>
internal static class DdsMipLayout
{
    /// <summary>Checks the complete mip payload and locates the requested level.</summary>
    /// <param name="header">The checked texture metadata.</param>
    /// <param name="sourceLength">The number of available file bytes.</param>
    /// <param name="level">The requested zero-based mip level.</param>
    /// <param name="cancellationToken">Cancels between levels.</param>
    /// <returns>The checked storage range.</returns>
    /// <exception cref="InvalidDataException">One or more mip levels are truncated.</exception>
    internal static DdsLevel Locate(in DdsHeader header, int sourceLength, int level, CancellationToken cancellationToken)
    {
        var available = sourceLength - header.DataOffset;
        var packed = TightPitch(header.Size.Width, header.Storage);
        var declared = (long)header.Pitch;
        var usablePitch = !header.Storage.IsCompressed && declared >= packed;
        var topPitch = usablePitch ? declared : packed;
        var alignedTop = usablePitch ? declared : AlignPitch(packed);
        var tightLength = TotalLength(header, topPitch, aligned: false, cancellationToken);
        var alignedLength = TotalLength(header, alignedTop, aligned: true, cancellationToken);
        var useAligned = !header.Storage.IsCompressed && UsesAlignedRows(available, packed, declared, tightLength, alignedLength);
        if (available < (useAligned ? alignedLength : tightLength))
        {
            throw new InvalidDataException("The DDS mip payload is truncated.");
        }

        return LocateLevel(header, level, useAligned ? alignedTop : topPitch, useAligned, cancellationToken);
    }

    /// <summary>Computes the number of bytes in a row without padding.</summary>
    /// <param name="width">The width of the mip in pixels.</param>
    /// <param name="storage">The channel or compressed block layout.</param>
    /// <returns>The byte count as a wide integer for validation.</returns>
    internal static long TightPitch(int width, in DdsStorage storage) =>
        storage.IsCompressed ? (long)BlockCount(width) * DdsBlockDecoder.GetBlockLength(storage.Block) : (long)width * storage.Masks.Bytes;

    /// <summary>Computes the number of blocks along a dimension, including any partial edge block.</summary>
    /// <param name="size">The pixel dimension.</param>
    /// <returns>The block count.</returns>
    internal static int BlockCount(int size) => ((size - 1) / DdsBlockDecoder.Edge) + 1;

    /// <summary>Computes the number of stored rows or block rows.</summary>
    /// <param name="height">The height in pixels.</param>
    /// <param name="storage">The channel or block layout.</param>
    /// <returns>The row count.</returns>
    internal static int RowCount(int height, in DdsStorage storage) => storage.IsCompressed ? BlockCount(height) : height;

    /// <summary>Rounds a row pitch up to a DWORD boundary.</summary>
    /// <param name="pitch">The row length in bytes.</param>
    /// <returns>The aligned row pitch.</returns>
    private static long AlignPitch(long pitch) => (pitch + (sizeof(uint) - 1)) & ~(sizeof(uint) - 1L);

    /// <summary>Distinguishes padded legacy rows from tightly packed mip data.</summary>
    /// <param name="available">The available payload bytes.</param>
    /// <param name="packed">The tight top-level row size.</param>
    /// <param name="declared">The top-level pitch from the header.</param>
    /// <param name="tightLength">The payload length with tightly packed lower levels.</param>
    /// <param name="alignedLength">The payload length with DWORD-aligned lower levels.</param>
    /// <returns>Whether the payload matches the aligned layout.</returns>
    private static bool UsesAlignedRows(long available, long packed, long declared, long tightLength, long alignedLength) =>
        alignedLength == available || (declared > packed && declared == AlignPitch(packed) && available >= alignedLength && available != tightLength);

    /// <summary>Computes the complete payload length under one alignment convention.</summary>
    /// <param name="header">The checked texture metadata.</param>
    /// <param name="topPitch">The top-level row pitch.</param>
    /// <param name="aligned">Whether lower-level rows are DWORD aligned.</param>
    /// <param name="cancellationToken">Cancels between levels.</param>
    /// <returns>The number of bytes across all mip levels.</returns>
    private static long TotalLength(in DdsHeader header, long topPitch, bool aligned, CancellationToken cancellationToken)
    {
        var total = topPitch * RowCount(header.Size.Height, header.Storage);
        for (var level = 1; level < header.LevelCount; level++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var size = DdsHeader.SizeAt(header.Size, level);
            var pitch = TightPitch(size.Width, header.Storage);
            total += (aligned ? AlignPitch(pitch) : pitch) * RowCount(size.Height, header.Storage);
        }

        return total;
    }

    /// <summary>Walks the checked payload to the requested level.</summary>
    /// <param name="header">The checked texture metadata.</param>
    /// <param name="level">The requested mip level.</param>
    /// <param name="topPitch">The top-level row pitch.</param>
    /// <param name="aligned">Whether lower-level rows are DWORD aligned.</param>
    /// <param name="cancellationToken">Cancels between levels.</param>
    /// <returns>The checked storage range.</returns>
    private static DdsLevel LocateLevel(in DdsHeader header, int level, long topPitch, bool aligned, CancellationToken cancellationToken)
    {
        var offset = header.DataOffset;
        var pitch = topPitch;
        var size = header.Size;
        for (var index = 0; index < level; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            offset += (int)(pitch * RowCount(size.Height, header.Storage));
            size = DdsHeader.SizeAt(header.Size, index + 1);
            var packed = TightPitch(size.Width, header.Storage);
            pitch = aligned ? AlignPitch(packed) : packed;
        }

        return new(size, offset, (int)pitch, (int)(pitch * RowCount(size.Height, header.Storage)));
    }
}
