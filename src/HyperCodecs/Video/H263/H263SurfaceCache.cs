// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Keeps a bounded set of reusable H.263 surfaces.</summary>
internal sealed class H263SurfaceCache
{
    /// <summary>The number of surfaces used by scratch that is not shared with reconstruction.</summary>
    private const int ScratchCapacity = 2;

    /// <summary>The free surfaces in order of return, newest last.</summary>
    private readonly List<VideoFrame> _surfaces;

    /// <summary>Initializes a new instance of the <see cref="H263SurfaceCache"/> class.</summary>
    internal H263SurfaceCache()
        : this(ScratchCapacity)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="H263SurfaceCache"/> class.</summary>
    /// <param name="capacity">The number of surfaces to retain.</param>
    internal H263SurfaceCache(int capacity) => _surfaces = [with(capacity)];

    /// <summary>Takes an available surface with the requested size.</summary>
    /// <param name="width">The required luma stride.</param>
    /// <param name="height">The required luma height.</param>
    /// <param name="time">The picture presentation time.</param>
    /// <returns>A writable eight-bit 4:2:0 picture.</returns>
    internal VideoFrame Rent(int width, int height, double time)
    {
        for (var index = _surfaces.Count - 1; index >= 0; index--)
        {
            var frame = _surfaces[index];
            if (frame.Width != width || frame.Height != height)
            {
                continue;
            }

            _surfaces.RemoveAt(index);
            frame.Time = time;
            return frame;
        }

        return new(width, height, time);
    }

    /// <summary>Gets reusable scratch that is never published or retained by another operation.</summary>
    /// <param name="geometry">The picture dimensions including partial macroblocks.</param>
    /// <returns>The scratch surface for this call.</returns>
    internal VideoFrame GetScratch(H263Format geometry)
    {
        var frame = Rent(geometry.CodedWidth, geometry.CodedHeight, 0);
        Return(frame);
        return frame;
    }

    /// <summary>Returns a surface unrelated to any active reference or displayed picture.</summary>
    /// <param name="frame">The owned surface to retain.</param>
    internal void Return(VideoFrame frame)
    {
        if (_surfaces.Count == _surfaces.Capacity)
        {
            _surfaces.RemoveAt(0);
        }

        _surfaces.Add(frame);
    }

    /// <summary>Releases all retained surfaces.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Clear() => _surfaces.Clear();
}
