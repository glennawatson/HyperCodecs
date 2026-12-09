// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Tests the bounded set of reusable H.263 surfaces.</summary>
public sealed class H263SurfaceCacheTests
{
    /// <summary>The width and height of the test surfaces.</summary>
    private const int Side = 16;

    /// <summary>Checks that a full cache drops its oldest surface and hands out the newest first.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Return_FullCache_DropsTheOldestSurface()
    {
        var cache = new H263SurfaceCache(1);
        var oldest = new VideoFrame(Side, Side, 0);
        var newest = new VideoFrame(Side, Side, 0);
        cache.Return(oldest);
        cache.Return(newest);
        var first = cache.Rent(Side, Side, 0);
        var second = cache.Rent(Side, Side, 0);
        await Assert.That(first).IsSameReferenceAs(newest);
        await Assert.That(second).IsNotSameReferenceAs(oldest);
    }
}
