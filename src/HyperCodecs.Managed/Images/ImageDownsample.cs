// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images;

/// <summary>Combines whole-box reduction with a final exact-size interpolation.</summary>
internal static class ImageDownsample
{
    /// <summary>The largest intermediate raster held on the stack.</summary>
    private const int StackBytes = 1024;

    /// <summary>Chooses a reduction factor that leaves both intermediate dimensions at or above the target.</summary>
    /// <param name="pixels">The exact input span.</param>
    /// <param name="source">The input dimensions.</param>
    /// <param name="size">The output dimensions.</param>
    /// <param name="layout">The packed layout.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="cancellationToken">Cancels reduction and interpolation.</param>
    [SkipLocalsInit]
    internal static void Run(ReadOnlySpan<byte> pixels, ImageSize source, ImageSize size, ImageResampleLayout layout, Span<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var factor = Math.Min(source.Width / size.Width, source.Height / size.Height);
        if (factor == 1)
        {
            BilinearImageResize.Run(pixels, source, size, layout, destination, cancellationToken);
            return;
        }

        var plan = ImageAreaPlan.CreateBox(source, factor, layout);
        if (plan.Destination == size)
        {
            ImageAreaReduction.Run(pixels, destination, plan, cancellationToken);
            return;
        }

        ArgumentOutOfRangeException.ThrowIfEqual(pixels.Overlaps(destination), true, nameof(destination));
        var length = plan.DestinationBytes;
        byte[]? rented = null;
        Span<byte> intermediate = length <= StackBytes ? stackalloc byte[length] : (rented = ArrayPool<byte>.Shared.Rent(length)).AsSpan(0, length);
        try
        {
            ImageAreaReduction.Run(pixels, intermediate, plan, cancellationToken);
            BilinearImageResize.Run(intermediate, plan.Destination, size, layout, destination, cancellationToken);
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<byte>.Shared.Return(rented);
            }
        }
    }
}
