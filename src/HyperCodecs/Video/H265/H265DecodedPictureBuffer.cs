// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H265;

/// <summary>The decoded picture buffer: the pictures kept for reference or waiting for output, and the bumping process that releases them in output order (C.5.2).</summary>
[DebuggerDisplay("H265Dpb: {Pictures.Count} pictures")]
internal sealed class H265DecodedPictureBuffer
{
    /// <summary>Gets the pictures in the buffer.</summary>
    internal List<H265Picture> Pictures { get; } = [];

    /// <summary>Empties the buffer without output.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Clear() => Pictures.Clear();

    /// <summary>Takes out the pictures that are neither waiting for output nor used for reference.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void RemoveUnused() =>
        Pictures.RemoveAll(static picture => !picture.NeededForOutput && picture.ReferenceState == 0);

    /// <summary>Counts the pictures waiting for output.</summary>
    /// <returns>The count.</returns>
    internal int CountWaiting()
    {
        var count = 0;
        foreach (var picture in Pictures)
        {
            if (picture.NeededForOutput)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Takes the waiting picture that comes first in output order.</summary>
    /// <returns>The picture, or <see langword="null"/> when none waits.</returns>
    internal H265Picture? TakeNext()
    {
        H265Picture? best = null;
        foreach (var picture in Pictures)
        {
            if (picture.NeededForOutput && (best is null || picture.PictureOrderCount < best.PictureOrderCount))
            {
                best = picture;
            }
        }

        if (best is not null)
        {
            best.NeededForOutput = false;
        }

        return best;
    }

    /// <summary>Takes the frame of the waiting picture that comes first in output order.</summary>
    /// <returns>The frame, or <see langword="null"/> when no picture waits or the one that does has no frame.</returns>
    internal VideoFrame? TakeNextFrame()
    {
        var picture = TakeNext();
        if (picture?.OutputFrame is not { } frame)
        {
            return null;
        }

        picture.OutputFrame = null;
        return frame;
    }

    /// <summary>Tells whether the bumping process must output a picture before the next one is decoded (C.5.2.2).</summary>
    /// <param name="ordering">The buffer limits of the sequence.</param>
    /// <returns><see langword="true"/> when a picture must be output now.</returns>
    internal bool MustBump(H265SubLayerOrdering ordering)
    {
        var waiting = CountWaiting();
        return waiting > 0 && (waiting > ordering.MaximumNumberReorder || LatencyExceeded(ordering) || Pictures.Count >= ordering.MaximumDecodedPictureBuffering);
    }

    /// <summary>Tells whether a waiting picture has waited longer than the sequence allows.</summary>
    /// <param name="ordering">The buffer limits of the sequence.</param>
    /// <returns><see langword="true"/> when a picture must be output now.</returns>
    internal bool LatencyExceeded(H265SubLayerOrdering ordering)
    {
        if (ordering.MaximumLatencyIncreasePlus1 == 0)
        {
            return false;
        }

        var limit = ordering.MaximumNumberReorder + ordering.MaximumLatencyIncreasePlus1 - 1;
        foreach (var picture in Pictures)
        {
            if (picture.NeededForOutput && picture.LatencyCount >= limit)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Counts one more decoded picture against every picture that waits for output and comes after the new picture in output order.</summary>
    /// <param name="pictureOrderCount">The picture order count of the picture just decoded.</param>
    internal void AgeFollowing(int pictureOrderCount)
    {
        foreach (var picture in Pictures)
        {
            if (picture.NeededForOutput && picture.PictureOrderCount > pictureOrderCount)
            {
                picture.LatencyCount++;
            }
        }
    }
}
