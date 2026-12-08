// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jbig2;

/// <summary>The caller's page storage in red-green-blue-alpha or T.88 packed black-one form.</summary>
/// <param name="data">The exact writable output span.</param>
/// <param name="size">The visible page dimensions.</param>
/// <param name="packed">Whether pixels occupy one bit instead of four bytes.</param>
internal ref struct Jbig2PagePixels(Span<byte> data, ImageSize size, bool packed)
{
    /// <summary>The caller's packed or red-green-blue-alpha output.</summary>
    private readonly Span<byte> _data = data;

    /// <summary>The page's current pixel state.</summary>
    private Jbig2PagePixelState _state;

    /// <summary>Records the default shade and delays filling packed storage until it is first needed.</summary>
    /// <param name="black">Whether the default pixel is black.</param>
    /// <param name="cancellationToken">Cancels the fill.</param>
    internal void Prepare(bool black, CancellationToken cancellationToken)
    {
        _state = black ? Jbig2PagePixelState.EmptyBlack : Jbig2PagePixelState.EmptyWhite;
        if (!packed)
        {
            EnsureInitialized(cancellationToken);
        }
    }

    /// <summary>Fills the untouched page if no earlier region wrote its initial pixels.</summary>
    /// <param name="cancellationToken">Cancels the fill.</param>
    internal void EnsureInitialized(CancellationToken cancellationToken)
    {
        switch (_state)
        {
            case Jbig2PagePixelState.EmptyWhite:
            {
                Fill(false, cancellationToken);
                break;
            }

            case Jbig2PagePixelState.EmptyBlack:
            {
                Fill(true, cancellationToken);
                break;
            }

            default:
            {
                return;
            }
        }

        _state = Jbig2PagePixelState.Populated;
    }

    /// <summary>Combines an immediate region with the visible part of the page.</summary>
    /// <param name="bitmap">The decoded packed region.</param>
    /// <param name="cancellationToken">Cancels composition.</param>
    internal void Draw(in RegionBitmap bitmap, CancellationToken cancellationToken)
    {
        if (!packed)
        {
            RegionComposition.Draw(bitmap.Pixels, bitmap.Region, size, _data, cancellationToken);
            return;
        }

        var region = bitmap.Region;
        if (region.X >= size.Width || region.Y >= size.Height)
        {
            return;
        }

        var sourceStride = BilevelBitmap.GetStride(region.Size.Width);
        var targetStride = BilevelBitmap.GetStride(size.Width);
        var width = Math.Min(region.Size.Width, size.Width - (int)region.X);
        var height = Math.Min(region.Size.Height, size.Height - (int)region.Y);
        EnsureInitialized(cancellationToken);
        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = bitmap.Pixels.Slice(y * sourceStride, sourceStride);
            var output = _data.Slice(((int)region.Y + y) * targetStride, targetStride);
            PackedRegionRows.Combine(input, output, 0, (int)region.X, width, region.Operation);
        }
    }

    /// <summary>Decodes a full-page region in-place when no existing pixels need blending.</summary>
    /// <param name="payload">The complete encoded generic region.</param>
    /// <param name="streamingLength">Whether the region has a streaming trailer.</param>
    /// <param name="region">The validated region geometry and combination operator.</param>
    /// <param name="cancellationToken">Cancels reconstruction.</param>
    /// <returns>True when the region decoded directly to the page.</returns>
    internal bool TryDecodeGeneric(
        scoped ReadOnlySpan<byte> payload,
        bool streamingLength,
        GenericRegion region,
        CancellationToken cancellationToken)
    {
        if (!packed || region.X != 0 || region.Y != 0 || region.Size != size)
        {
            return false;
        }

        // Replacing the page, or OR onto an untouched white page, does not need an intermediate bitmap.
        if (region.Operation != GenericRegions.Replace && (_state != Jbig2PagePixelState.EmptyWhite || region.Operation != 0))
        {
            return false;
        }

        GenericRegions.DecodeInto(payload, streamingLength, region, _data, cancellationToken);
        _state = Jbig2PagePixelState.Populated;
        return true;
    }

    /// <summary>Captures the current page beneath a direct refinement region.</summary>
    /// <param name="region">The region that needs a copy of the current page.</param>
    /// <param name="cancellationToken">Cancels copying.</param>
    /// <returns>The packed reference bitmap and its rental.</returns>
    internal RegionBitmap Snapshot(GenericRegion region, CancellationToken cancellationToken)
    {
        EnsureInitialized(cancellationToken);
        if (!packed)
        {
            return RegionComposition.Snapshot(region, size, _data, cancellationToken);
        }

        // Only cancellation can interrupt the copy, and a rental that is not returned to the pool is simply replaced later.
        var bitmap = RegionBitmap.Rent(region);
        CopyReference(bitmap, cancellationToken);
        return bitmap;
    }

    /// <summary>Fills page storage in cancellation-aware blocks.</summary>
    /// <typeparam name="T">The native sample storage type.</typeparam>
    /// <param name="pixels">The exact output samples.</param>
    /// <param name="value">The representation of the page's default shade.</param>
    /// <param name="cancellationToken">Cancels the fill.</param>
    private static void FillBlocks<T>(Span<T> pixels, T value, CancellationToken cancellationToken)
        where T : unmanaged
    {
        const int FillBlock = 0x1000;
        for (var offset = 0; offset < pixels.Length;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var block = pixels.Slice(offset, Math.Min(FillBlock, pixels.Length - offset));
            block.Fill(value);
            offset += block.Length;
        }
    }

    /// <summary>Writes the page's starting shade in the chosen representation.</summary>
    /// <param name="black">Whether the starting shade is black.</param>
    /// <param name="cancellationToken">Cancels the fill.</param>
    private readonly void Fill(bool black, CancellationToken cancellationToken)
    {
        if (packed)
        {
            FillBlocks(_data, black ? byte.MaxValue : byte.MinValue, cancellationToken);
        }
        else
        {
            FillBlocks(MemoryMarshal.Cast<byte, uint>(_data), black ? RegionComposition.OpaqueBlack : uint.MaxValue, cancellationToken);
        }
    }

    /// <summary>Copies page row windows into a zero-filled refinement reference.</summary>
    /// <param name="bitmap">The requested region and its rented storage.</param>
    /// <param name="cancellationToken">Cancels copying.</param>
    private readonly void CopyReference(in RegionBitmap bitmap, CancellationToken cancellationToken)
    {
        var region = bitmap.Region;
        bitmap.Pixels.Clear();
        if (region.X >= size.Width || region.Y >= size.Height)
        {
            return;
        }

        var sourceStride = BilevelBitmap.GetStride(size.Width);
        var targetStride = BilevelBitmap.GetStride(region.Size.Width);
        var width = Math.Min(region.Size.Width, size.Width - (int)region.X);
        var height = Math.Min(region.Size.Height, size.Height - (int)region.Y);
        for (var y = 0; y < height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var input = _data.Slice(((int)region.Y + y) * sourceStride, sourceStride);
            var output = bitmap.Pixels.Slice(y * targetStride, targetStride);
            PackedRegionRows.Combine(input, output, (int)region.X, 0, width, PackedRegionRows.Replace);
        }
    }
}
