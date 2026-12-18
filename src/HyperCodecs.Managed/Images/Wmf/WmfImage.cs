// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Wmf;

/// <summary>Reads standard and placeable Windows metafiles and rasterizes supported vector records.</summary>
internal static class WmfImage
{
    /// <summary>The maximum number of graphics object entries held on the stack.</summary>
    private const int StackObjects = 32;

    /// <summary>The maximum number of nested saved contexts supported by playback.</summary>
    private const int MaximumSavedContexts = 64;

    /// <summary>Recognizes a standard or placeable WMF header.</summary>
    /// <param name="data">The candidate metafile bytes.</param>
    /// <returns>Whether the prefix identifies a WMF metafile.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool IsMatch(ReadOnlySpan<byte> data) => WmfHeader.Matches(data);

    /// <summary>Reads the natural image size, using 96 dpi for placeable frames.</summary>
    /// <param name="data">The standard or placeable metafile.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The natural image size in pixels.</returns>
    internal static ImageSize ReadSize(ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var header = WmfHeader.Read(data);
        return WmfFrame.Read(data, in header, cancellationToken).Size;
    }

    /// <summary>Renders supported metafile records into a transparent, top-down RGBA viewport.</summary>
    /// <param name="data">The standard or placeable metafile.</param>
    /// <param name="width">The output viewport width in pixels.</param>
    /// <param name="height">The output viewport height in pixels.</param>
    /// <param name="destination">The output buffer, at least four bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels parsing and rasterization.</param>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer cannot hold the viewport.</exception>
    /// <exception cref="InvalidDataException">The dimensions or record stream are malformed.</exception>
    /// <exception cref="NotSupportedException">The metafile needs an unsupported operation or exceeds the playback work budget.</exception>
    internal static void RenderRedGreenBlueAlpha32(ReadOnlySpan<byte> data, int width, int height, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var size = new ImageSize(width, height);
        var bytes = size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, bytes, nameof(destination));

        var header = WmfHeader.Read(data);
        var frame = WmfFrame.Read(data, in header, cancellationToken);
        var pool = ArrayPool<WmfObject>.Shared;
        var rented = header.ObjectCount > StackObjects ? pool.Rent(header.ObjectCount) : null;
        try
        {
            Span<WmfObject> storage = rented is null ? stackalloc WmfObject[StackObjects] : rented;
            var slots = storage[..header.ObjectCount];
            var records = new WmfRecords(data, in header);
            var pixels = destination[..bytes];
            pixels.Clear();
            Play(ref records, WmfContext.Start(frame, size), pixels, width, slots, cancellationToken);
        }
        finally
        {
            if (rented is not null)
            {
                pool.Return(rented);
            }
        }
    }

    /// <summary>Plays complete records in order using per-image state and scratch storage.</summary>
    /// <param name="records">The bounded record iterator.</param>
    /// <param name="context">The initial playback state.</param>
    /// <param name="pixels">The exact viewport byte span.</param>
    /// <param name="width">The viewport width in pixels.</param>
    /// <param name="slots">The allocated graphics object slots.</param>
    /// <param name="cancellationToken">Cancels playback.</param>
    /// <exception cref="NotSupportedException">The stream requires an unsupported record.</exception>
    private static void Play(
        scoped ref WmfRecords records,
        WmfContext context,
        scoped Span<byte> pixels,
        int width,
        scoped Span<WmfObject> slots,
        CancellationToken cancellationToken)
    {
        var canvas = new WmfCanvas(pixels, width, cancellationToken);
        var objects = new WmfObjects(slots);
        Span<WmfContext> stack = stackalloc WmfContext[MaximumSavedContexts];
        var saved = new WmfSavedContexts(stack);
        while (records.Read(out var type, out var parameters, cancellationToken))
        {
            canvas.Spend(1);
            if (!WmfDrawing.TryApply(type, parameters, ref context, ref canvas, cancellationToken)
                && !WmfPlaybackMapping.TryApply(type, parameters, ref context)
                && !WmfPlaybackState.TryApply(type, parameters, ref context, ref objects, ref saved, ref canvas))
            {
                throw new NotSupportedException($"WMF record function 0x{(int)type:X2} is not supported.");
            }
        }
    }
}
