// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jbig2;

/// <summary>A rented packed bitmap and its location and composition on the page.</summary>
/// <param name="Region">The region information.</param>
/// <param name="Buffer">The rented storage.</param>
/// <param name="Length">The number of bytes used in the rental.</param>
internal readonly record struct RegionBitmap(GenericRegion Region, byte[] Buffer, int Length)
{
    /// <summary>Gets the writable packed pixels without the unused rental capacity.</summary>
    internal Span<byte> Pixels => Buffer.AsSpan(0, Length);

    /// <summary>Rents storage for a region after checking the dimensions.</summary>
    /// <param name="region">The region information.</param>
    /// <returns>The packed bitmap, with uninitialized pixel contents.</returns>
    internal static RegionBitmap Rent(GenericRegion region)
    {
        var size = region.Size;
        if (size.Height == 0)
        {
            return new(region, [], 0);
        }

        _ = size.RedGreenBlueAlphaByteCount;
        var length = BilevelBitmap.GetStride(size.Width) * size.Height;
        return new(region, ArrayPool<byte>.Shared.Rent(length), length);
    }

    /// <summary>Returns the rented buffer once its last segment has consumed it.</summary>
    internal void Release()
    {
        if (Length == 0)
        {
            return;
        }

        ArrayPool<byte>.Shared.Return(Buffer);
    }
}
