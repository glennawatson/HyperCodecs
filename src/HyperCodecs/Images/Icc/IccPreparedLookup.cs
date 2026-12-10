// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>
/// A device-to-sRGB lookup evaluated once per profile and kept for any number of 8-bit rows. Every table node already holds
/// its linear sRGB colour after every profile stage and the intent mapping, so a pixel only interpolates the grid and quantizes.
/// Rows may run on several threads at once, and the transform holds
/// pooled memory until disposed.
/// </summary>
[DebuggerDisplay("IccPreparedLookup {ChannelCount} device channels")]
public sealed class IccPreparedLookup : IDisposable
{
    /// <summary>The bytes in one blue-green-red-alpha pixel.</summary>
    private const int BlueGreenRedAlphaBytes = 4;

    /// <summary>The device channel count with two axes.</summary>
    private const int TwoChannels = 2;

    /// <summary>The bytes in one red-green-blue pixel.</summary>
    private const int RedGreenBlueBytes = 3;

    /// <summary>The bit offset of green in a packed pixel.</summary>
    private const int GreenShift = 8;

    /// <summary>The bit offset of the third byte in a packed pixel.</summary>
    private const int ThirdShift = GreenShift + GreenShift;

    /// <summary>The bit offset of alpha in a packed pixel.</summary>
    private const int AlphaShift = ThirdShift + GreenShift;

    /// <summary>The pixels converted between cancellation checks.</summary>
    private const int CancellationInterval = 4096;

    /// <summary>Each device byte's cell address and fraction, one table per channel.</summary>
    private readonly IccLookupByteCell[] _cells;

    /// <summary>Four floats per grid node: linear red, green and blue, then padding.</summary>
    private readonly float[] _nodes;

    /// <summary>One once the pooled tables have been returned.</summary>
    private int _disposed;

    /// <summary>Initializes a new instance of the <see cref="IccPreparedLookup"/> class.</summary>
    /// <param name="channels">The number of device channels.</param>
    /// <param name="cells">The rented cell tables.</param>
    /// <param name="nodes">The rented sRGB grid.</param>
    internal IccPreparedLookup(int channels, IccLookupByteCell[] cells, float[] nodes)
    {
        ChannelCount = channels;
        _cells = cells;
        _nodes = nodes;
    }

    /// <summary>Gets the number of device channels per pixel.</summary>
    public int ChannelCount { get; }

    /// <summary>Converts 8-bit device pixels to straight sRGB with separate opacity.</summary>
    /// <param name="source">Device pixels in profile channel order, one byte per channel.</param>
    /// <param name="opacity">One opacity byte per pixel, or empty for opaque output.</param>
    /// <param name="destination">Four bytes per pixel in blue, green, red, alpha order. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels conversion. A destination prefix may already be written.</param>
    /// <exception cref="ArgumentException">The source ends with a partial pixel, or the opacity does not match the pixel count.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="ObjectDisposedException">The transform was disposed.</exception>
    public void TransformToBlueGreenRedAlpha(ReadOnlySpan<byte> source, ReadOnlySpan<byte> opacity, Span<byte> destination, CancellationToken cancellationToken)
    {
        var pixels = Check(source, destination, BlueGreenRedAlphaBytes, cancellationToken);
        if (!opacity.IsEmpty && opacity.Length != pixels)
        {
            throw new ArgumentException("The opacity must hold one byte per pixel.", nameof(opacity));
        }

        var output = MemoryMarshal.Cast<byte, uint>(destination[..(pixels * BlueGreenRedAlphaBytes)]);
        var last = FirstMiss(source, pixels);
        uint color = 0;
        for (var index = 0; index < pixels; index++)
        {
            if (index % CancellationInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var key = Key(source, index);
            if (key != last)
            {
                color = Sample(source.Slice(index * ChannelCount, ChannelCount));
                last = key;
            }

            var alpha = opacity.IsEmpty ? byte.MaxValue : opacity[index];
            output[index] = BitConverter.IsLittleEndian ? color | ((uint)alpha << AlphaShift) : BinaryPrimitives.ReverseEndianness(color | ((uint)alpha << AlphaShift));
        }
    }

    /// <summary>Converts 8-bit device pixels to packed sRGB with no alpha.</summary>
    /// <param name="source">Device pixels in profile channel order, one byte per channel.</param>
    /// <param name="destination">Three bytes per pixel in red, green, blue order. Extra bytes are unchanged.</param>
    /// <param name="cancellationToken">Cancels conversion. A destination prefix may already be written.</param>
    /// <exception cref="ArgumentException">The source ends with a partial pixel.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="ObjectDisposedException">The transform was disposed.</exception>
    public void TransformToRedGreenBlue(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var pixels = Check(source, destination, RedGreenBlueBytes, cancellationToken);
        var last = FirstMiss(source, pixels);
        uint color = 0;
        for (var index = 0; index < pixels; index++)
        {
            if (index % CancellationInterval == 0)
            {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var key = Key(source, index);
            if (key != last)
            {
                color = Sample(source.Slice(index * ChannelCount, ChannelCount));
                last = key;
            }

            var target = destination.Slice(index * RedGreenBlueBytes, RedGreenBlueBytes);
            target[0] = (byte)(color >> ThirdShift);
            target[1] = (byte)(color >> GreenShift);
            target[RedGreenBlueBytes - 1] = (byte)color;
        }
    }

    /// <summary>Returns the pooled tables. Later conversions throw.</summary>
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        ArrayPool<IccLookupByteCell>.Shared.Return(_cells);
        ArrayPool<float>.Shared.Return(_nodes);
    }

    /// <summary>Interpolates one pixel through the prepared grid.</summary>
    /// <param name="pixel">The pixel's device bytes.</param>
    /// <returns>The sRGB colour with blue in the low byte, then green, then red.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal uint Sample(ReadOnlySpan<byte> pixel)
    {
        ref var nodes = ref MemoryMarshal.GetArrayDataReference(_nodes);
        ref var cells = ref MemoryMarshal.GetArrayDataReference(_cells);
        var value = ChannelCount switch
        {
            1 => IccPreparedLookupSampler.Line(ref nodes, Unsafe.Add(ref cells, pixel[0])),
            TwoChannels => IccPreparedLookupSampler.Plane(ref nodes, Unsafe.Add(ref cells, pixel[0]), Unsafe.Add(ref cells, IccLookupColorLookupTable.ByteDomain + pixel[1])),
            RedGreenBlueBytes => IccPreparedLookupSampler.Tetrahedron(ref nodes, Cell(ref cells, pixel, 0), Cell(ref cells, pixel, 1), Cell(ref cells, pixel, RedGreenBlueBytes - 1)),
            _ => IccPreparedLookupSampler.FourAxes(ref nodes, ref cells, pixel),
        };

        // The grid holds linear light, so quantizing with the exact transfer table rounds the same way as the per-pixel transform.
        return IccSrgbTransfer.Encode(value.GetElement(RedGreenBlueBytes - 1))
            | ((uint)IccSrgbTransfer.Encode(value.GetElement(1)) << GreenShift)
            | ((uint)IccSrgbTransfer.Encode(value.GetElement(0)) << ThirdShift);
    }

    /// <summary>Reads one channel's cell for a pixel.</summary>
    /// <param name="cells">The first cell table.</param>
    /// <param name="pixel">The pixel's device bytes.</param>
    /// <param name="channel">The channel.</param>
    /// <returns>The channel's cell.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static IccLookupByteCell Cell(ref IccLookupByteCell cells, ReadOnlySpan<byte> pixel, int channel) =>
        Unsafe.Add(ref cells, (channel * IccLookupColorLookupTable.ByteDomain) + pixel[channel]);

    /// <summary>Packs a pixel's device bytes into one key so a repeated pixel reuses the previous colour.</summary>
    /// <param name="source">The packed row.</param>
    /// <param name="index">The pixel.</param>
    /// <returns>The key, unique for every pixel of the transform's channel count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private uint Key(ReadOnlySpan<byte> source, int index)
    {
        var start = index * ChannelCount;
        return ChannelCount switch
        {
            1 => source[start],
            TwoChannels => BinaryPrimitives.ReadUInt16LittleEndian(source[start..]),
            RedGreenBlueBytes => source[start] | ((uint)source[start + 1] << GreenShift) | ((uint)source[start + RedGreenBlueBytes - 1] << ThirdShift),
            _ => BinaryPrimitives.ReadUInt32LittleEndian(source[start..]),
        };
    }

    /// <summary>Makes a key that differs from the first pixel's, so the first pixel is always converted.</summary>
    /// <param name="source">The packed row.</param>
    /// <param name="pixels">The number of pixels.</param>
    /// <returns>The starting key.</returns>
    private uint FirstMiss(ReadOnlySpan<byte> source, int pixels) => pixels == 0 ? 0 : ~Key(source, 0);

    /// <summary>Validates a conversion's buffers.</summary>
    /// <param name="source">The device pixels.</param>
    /// <param name="destination">The output.</param>
    /// <param name="pixelBytes">The output bytes per pixel.</param>
    /// <param name="cancellationToken">Cancels conversion.</param>
    /// <returns>The number of pixels.</returns>
    /// <exception cref="ObjectDisposedException">The transform was disposed.</exception>
    /// <exception cref="OperationCanceledException">The conversion was cancelled.</exception>
    /// <exception cref="ArgumentException">The source ends with a partial pixel.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    private int Check(ReadOnlySpan<byte> source, Span<byte> destination, int pixelBytes, CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
        cancellationToken.ThrowIfCancellationRequested();
        var pixels = Math.DivRem(source.Length, ChannelCount, out var tail);
        if (tail != 0)
        {
            throw new ArgumentException("The source contains a partial ICC device pixel.", nameof(source));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length / pixelBytes, pixels, nameof(destination));
        return pixels;
    }
}
