// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperCodecs.Images;

namespace HyperCodecs.Imaging;

/// <summary>
/// The source pixels and weights of one resize, worked out once so a stream of frames of the same sizes, such as video, does not work
/// them out again for every frame. A plan only reads its weights while resampling, so several threads may use it at once. Dispose it
/// to return its arrays to the shared pool.
/// </summary>
[DebuggerDisplay("ImageResamplePlan {Source} to {Result} {Kernel}")]
public sealed class ImageResamplePlan : IDisposable
{
    /// <summary>Whether the plan was disposed: 0 or 1.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="ImageResamplePlan"/> class.</summary>
    /// <param name="source">The source size.</param>
    /// <param name="result">The result size.</param>
    /// <param name="kernel">The curve.</param>
    /// <param name="axes">The weights, which the plan owns.</param>
    private ImageResamplePlan(ImageSize source, ImageSize result, ImageResampleKernel kernel, in ResampleAxes axes)
    {
        Source = source;
        Result = result;
        Kernel = kernel;
        Axes = axes;
    }

    /// <summary>Gets the source size.</summary>
    public ImageSize Source { get; }

    /// <summary>Gets the result size.</summary>
    public ImageSize Result { get; }

    /// <summary>Gets the curve.</summary>
    public ImageResampleKernel Kernel { get; }

    /// <summary>Gets the weights across and down.</summary>
    internal ResampleAxes Axes { get; }

    /// <summary>Works out a resize.</summary>
    /// <param name="source">The source size.</param>
    /// <param name="result">The result size.</param>
    /// <param name="kernel">The curve.</param>
    /// <returns>The plan, which the caller disposes.</returns>
    /// <exception cref="ArgumentOutOfRangeException">A dimension is not positive, or the curve is unknown.</exception>
    public static ImageResamplePlan Create(ImageSize source, ImageSize result, ImageResampleKernel kernel)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(source.Width, nameof(source));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(source.Height, nameof(source));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(result.Width, nameof(result));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(result.Height, nameof(result));
        _ = ResampleKernels.Radius(kernel);
        var across = ResampleAxis.Create(source.Width, result.Width, kernel);
        try
        {
            return new(source, result, kernel, new(across, ResampleAxis.Create(source.Height, result.Height, kernel)));
        }
        catch
        {
            across.Dispose();
            throw;
        }
    }

    /// <summary>Returns the weights to the shared pool. Later uses of the plan throw.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        Axes.Across.Dispose();
        Axes.Down.Dispose();
    }

    /// <summary>Throws if the plan was disposed.</summary>
    /// <exception cref="ObjectDisposedException">The plan was disposed.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
}
