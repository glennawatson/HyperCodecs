// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using HyperCodecs.Images.Bmp;

namespace HyperCodecs.Images.Wmf;

/// <summary>A caller-owned RGBA surface and its remaining rendering budget.</summary>
internal ref struct WmfCanvas
{
    /// <summary>The minimum per-image budget, even for very small previews.</summary>
    private const int MinimumWork = 1_000_000;

    /// <summary>The number of units of raster work allowed per output pixel.</summary>
    private const int WorkPerPixel = 128;

    /// <summary>The absolute limit for one render, even on very large viewports.</summary>
    private const int MaximumWork = 1_000_000_000;

    /// <summary>The caller-owned pixels.</summary>
    private readonly Span<uint> _pixels;

    /// <summary>The number of pixels in a row.</summary>
    private readonly int _width;

    /// <summary>Cancels drawing work between scanlines and line segments.</summary>
    private readonly CancellationToken _cancellationToken;

    /// <summary>The work available to this render.</summary>
    private long _remainingWork;

    /// <summary>Initializes a new instance of the <see cref="WmfCanvas"/> struct.</summary>
    /// <param name="pixels">The packed RGBA bytes.</param>
    /// <param name="width">The row width in pixels.</param>
    /// <param name="cancellationToken">Cancels drawing.</param>
    internal WmfCanvas(Span<byte> pixels, int width, CancellationToken cancellationToken)
    {
        _pixels = MemoryMarshal.Cast<byte, uint>(pixels);
        _width = width;
        _cancellationToken = cancellationToken;
        _remainingWork = Math.Clamp((long)_pixels.Length * WorkPerPixel, MinimumWork, MaximumWork);
    }

    /// <summary>Accounts for a bounded unit of work and observes cancellation.</summary>
    /// <param name="work">The number of units used by the operation.</param>
    /// <exception cref="NotSupportedException">The requested work exceeds the remaining budget.</exception>
    internal void Spend(long work)
    {
        _cancellationToken.ThrowIfCancellationRequested();
        _remainingWork -= work;
        if (_remainingWork < 0)
        {
            throw new NotSupportedException("The WMF drawing exceeds the rendering work budget for this output size.");
        }
    }

    /// <summary>Writes a pixel that is already clipped to the output.</summary>
    /// <param name="x">The pixel column.</param>
    /// <param name="y">The pixel row.</param>
    /// <param name="color">The RGBA color in little-endian channel order.</param>
    internal void SetPixel(int x, int y, uint color) => _pixels[(y * _width) + x] = ToNative(color);

    /// <summary>Copies a clipped run of 24- or 32-bit BI_RGB samples into the raster.</summary>
    /// <param name="x">The first pixel column.</param>
    /// <param name="y">The pixel row.</param>
    /// <param name="samples">The packed BGR or BGRX samples, without padding.</param>
    /// <param name="sampleBytes">Bytes per source sample.</param>
    internal void CopyDeviceIndependentBitmapRun(int x, int y, scoped ReadOnlySpan<byte> samples, int sampleBytes)
    {
        var count = samples.Length / sampleBytes;
        Spend(count);
        var target = MemoryMarshal.AsBytes(_pixels.Slice((y * _width) + x, count));
        BmpBlueGreenRedRows.Decode(samples, target, sampleBytes, BmpBlueGreenRedRows.IsShuffleAccelerated);
    }

    /// <summary>Paints a clipped horizontal run.</summary>
    /// <param name="left">The inclusive start column.</param>
    /// <param name="right">The exclusive end column.</param>
    /// <param name="y">The pixel row.</param>
    /// <param name="color">The RGBA color in little-endian channel order.</param>
    internal void Fill(int left, int right, int y, uint color)
    {
        if (left >= right)
        {
            return;
        }

        var length = right - left;
        Spend(length);

        // Span.Fill uses SIMD where available and handles short and scalar tails.
        _pixels.Slice((y * _width) + left, length).Fill(ToNative(color));
    }

    /// <summary>Preserves RGBA byte order on both little- and big-endian hosts.</summary>
    /// <param name="color">The RGBA color in little-endian channel order.</param>
    /// <returns>The color as a native-order word.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint ToNative(uint color) => BinaryPrimitives.ReadUInt32LittleEndian(MemoryMarshal.AsBytes(new ReadOnlySpan<uint>(in color)));
}
