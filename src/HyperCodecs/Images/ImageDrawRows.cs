// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images;

/// <summary>Samples source rows into the destination, one tile of columns at a time so the working rows fit on the stack.</summary>
internal static class ImageDrawRows
{
    /// <summary>The destination columns sampled at once.</summary>
    private const int TileColumns = 256;

    /// <summary>Draws a checked plan.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="sourceLayout">The checked source layout.</param>
    /// <param name="destination">The destination pixels.</param>
    /// <param name="destinationLayout">The checked destination layout.</param>
    /// <param name="plan">The checked plan with a visible area.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    internal static void Draw(
        ReadOnlySpan<byte> source,
        ImageBufferLayout sourceLayout,
        Span<byte> destination,
        ImageBufferLayout destinationLayout,
        in ImageDrawPlan plan,
        CancellationToken cancellationToken)
    {
        var rows = new ImageDrawBuffers(source, sourceLayout, destination, destinationLayout);
        if (plan.IsDirect)
        {
            DrawDirect(rows, plan, cancellationToken);
            return;
        }

        var visible = plan.Visible;
        for (var x = visible.X; x < visible.X + visible.Width; x += TileColumns)
        {
            var tile = new ImageRectangle(x, visible.Y, Math.Min(TileColumns, visible.X + visible.Width - x), visible.Height);
            if (plan.IsUnscaled)
            {
                // At its own size both samplings pick the one source pixel under each destination pixel, so the rows are copied whole.
                DrawFadedTile(rows, plan.Options, tile, cancellationToken);
            }
            else if (plan.Options.Sampling == ImageSampling.Nearest)
            {
                DrawNearestTile(rows, plan.Options, tile, cancellationToken);
            }
            else
            {
                DrawBilinearTile(rows, plan.Options, tile, cancellationToken);
            }
        }
    }

    /// <summary>Combines unscaled source rows with the destination without copying them first.</summary>
    /// <param name="rows">The source and destination buffers.</param>
    /// <param name="plan">The plan.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    private static void DrawDirect(in ImageDrawBuffers rows, in ImageDrawPlan plan, CancellationToken cancellationToken)
    {
        var (options, visible) = plan;
        var sourceX = options.Source.X + (visible.X - options.Target.X);
        var sourceY = options.Source.Y + (visible.Y - options.Target.Y);
        for (var row = 0; row < visible.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            PremultipliedBlend.Compose(
                rows.DestinationRow(visible.X, visible.Y + row, visible.Width),
                rows.SourceRow(sourceX, sourceY + row, visible.Width),
                options.Blend);
        }
    }

    /// <summary>Draws one tile of an unscaled draw whose opacity is below 255, copying each source run before scaling it.</summary>
    /// <param name="rows">The source and destination buffers.</param>
    /// <param name="options">The draw options.</param>
    /// <param name="tile">The destination pixels of this tile.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    [SkipLocalsInit]
    private static void DrawFadedTile(in ImageDrawBuffers rows, in ImageDrawOptions options, ImageRectangle tile, CancellationToken cancellationToken)
    {
        Span<uint> line = stackalloc uint[TileColumns];
        line = line[..tile.Width];
        var sourceX = options.Source.X + (tile.X - options.Target.X);
        var sourceY = options.Source.Y - options.Target.Y;
        for (var y = tile.Y; y < tile.Y + tile.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows.SourceRow(sourceX, sourceY + y, tile.Width).CopyTo(line);
            PremultipliedBlend.Scale(line, options.Opacity);
            PremultipliedBlend.Compose(rows.DestinationRow(tile.X, y, tile.Width), line, options.Blend);
        }
    }

    /// <summary>Draws one tile by taking the nearest source pixel for each destination pixel.</summary>
    /// <param name="rows">The source and destination buffers.</param>
    /// <param name="options">The draw options.</param>
    /// <param name="tile">The destination pixels of this tile.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    [SkipLocalsInit]
    private static void DrawNearestTile(in ImageDrawBuffers rows, in ImageDrawOptions options, ImageRectangle tile, CancellationToken cancellationToken)
    {
        Span<int> columns = stackalloc int[TileColumns];
        Span<uint> line = stackalloc uint[TileColumns];
        columns = columns[..tile.Width];
        line = line[..tile.Width];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = NearestIndex(tile.X + index - options.Target.X, options.Source.Width, options.Target.Width);
        }

        var sampled = -1;
        for (var y = tile.Y; y < tile.Y + tile.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sourceRow = NearestIndex(y - options.Target.Y, options.Source.Height, options.Target.Height);
            if (sourceRow != sampled)
            {
                // Rows that a scale-up repeats keep the line already sampled.
                var from = rows.SourceRow(options.Source.X, options.Source.Y + sourceRow, options.Source.Width);
                for (var index = 0; index < line.Length; index++)
                {
                    line[index] = from[columns[index]];
                }

                ApplyOpacity(line, options.Opacity);
                sampled = sourceRow;
            }

            PremultipliedBlend.Compose(rows.DestinationRow(tile.X, y, tile.Width), line, options.Blend);
        }
    }

    /// <summary>Draws one tile by mixing the four nearest source pixels for each destination pixel.</summary>
    /// <param name="rows">The source and destination buffers.</param>
    /// <param name="options">The draw options.</param>
    /// <param name="tile">The destination pixels of this tile.</param>
    /// <param name="cancellationToken">Cancels between rows.</param>
    [SkipLocalsInit]
    private static void DrawBilinearTile(in ImageDrawBuffers rows, in ImageDrawOptions options, ImageRectangle tile, CancellationToken cancellationToken)
    {
        Span<BilinearSample> columns = stackalloc BilinearSample[TileColumns];
        Span<uint> line = stackalloc uint[TileColumns];
        columns = columns[..tile.Width];
        line = line[..tile.Width];
        for (var index = 0; index < columns.Length; index++)
        {
            columns[index] = BilinearSample.Locate(tile.X + index - options.Target.X, options.Source.Width, options.Target.Width);
        }

        var vectorize = Vector128.IsHardwareAccelerated;
        var sampled = new BilinearSample(-1, -1, 0);
        for (var y = tile.Y; y < tile.Y + tile.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var vertical = BilinearSample.Locate(y - options.Target.Y, options.Source.Height, options.Target.Height);
            if (vertical != sampled)
            {
                // Rows that a scale-up maps to the same two source rows at the same weight keep the line already mixed.
                var top = MemoryMarshal.AsBytes(rows.SourceRow(options.Source.X, options.Source.Y + vertical.First, options.Source.Width));
                var bottom = MemoryMarshal.AsBytes(rows.SourceRow(options.Source.X, options.Source.Y + vertical.Second, options.Source.Width));
                BilinearColor.Write(top, bottom, columns, MemoryMarshal.AsBytes(line), vertical.Weight, straightAlpha: false, vectorize);
                ApplyOpacity(line, options.Opacity);
                sampled = vertical;
            }

            PremultipliedBlend.Compose(rows.DestinationRow(tile.X, y, tile.Width), line, options.Blend);
        }
    }

    /// <summary>Scales a sampled line by the draw's opacity unless it is fully opaque.</summary>
    /// <param name="line">The sampled pixels.</param>
    /// <param name="opacity">The opacity, out of 255.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ApplyOpacity(Span<uint> line, byte opacity)
    {
        if (opacity != byte.MaxValue)
        {
            PremultipliedBlend.Scale(line, opacity);
        }
    }

    /// <summary>Maps a destination pixel centre to the nearest source pixel, breaking exact ties toward the higher index.</summary>
    /// <param name="offset">The destination offset from the target edge.</param>
    /// <param name="input">The source length.</param>
    /// <param name="output">The target length.</param>
    /// <returns>The source offset from the source rectangle's edge.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int NearestIndex(int offset, int input, int output)
    {
        const int Twice = 2;
        return (int)((((Twice * (long)offset) + 1) * input) / (Twice * (long)output));
    }
}
