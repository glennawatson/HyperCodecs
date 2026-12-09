// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Writes row samples after matching the native component grids.</summary>
internal static class Jpeg2000RowWriter
{
    /// <summary>The mask for polling once per 1024 samples in a row.</summary>
    private const int CancellationMask = 1023;

    /// <summary>Checks that a component grid references only available samples.</summary>
    /// <param name="plane">The component's offsets, bounds and range.</param>
    /// <param name="sampleCount">The number of native samples available.</param>
    /// <param name="maximumPrecision">The bit depth supported by the sample storage.</param>
    internal static void ValidatePlane(in Jpeg2000ComponentPlane plane, int sampleCount, int maximumPrecision)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(plane.Size.Width, nameof(plane));
        ArgumentOutOfRangeException.ThrowIfNegative(plane.Size.Height, nameof(plane));
        ArgumentOutOfRangeException.ThrowIfNegative(plane.SampleOffset, nameof(plane));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(plane.HorizontalSampling, nameof(plane));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(plane.VerticalSampling, nameof(plane));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(plane.Precision.Bits, nameof(plane));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(plane.Precision.Bits, maximumPrecision, nameof(plane));
        var end = plane.SampleOffset + ((long)plane.Size.Width * plane.Size.Height);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(end, sampleCount, nameof(plane));
    }

    /// <summary>Writes interleaved logical channels, undoing associated alpha when requested.</summary>
    /// <param name="rows">The decoded image and channel metadata.</param>
    /// <param name="y">The selected reference row.</param>
    /// <param name="channels">The logical channels in output order.</param>
    /// <param name="destination">The exact packed output row.</param>
    /// <param name="alpha">The selected opacity route.</param>
    /// <param name="premultiplied">Whether the source has premultiplied colours.</param>
    /// <param name="token">Cancels copying the row.</param>
    internal static void Write(Jpeg2000SampleRows rows, int y, ReadOnlySpan<int> channels, Span<byte> destination, Jpeg2000RowChannel alpha, bool premultiplied, CancellationToken token)
    {
        if (!premultiplied && Vector128.IsHardwareAccelerated && Jpeg2000DirectRows.TryWrite(rows, y, channels, destination, token))
        {
            return;
        }

        for (var index = 0; index < channels.Length; index++)
        {
            var channel = rows.GetChannel(channels[index], y);
            if (premultiplied)
            {
                WriteStraight(channel, alpha, destination[index..], channels.Length, token);
            }
            else
            {
                WriteSingle(channel, destination[index..], channels.Length, token);
            }
        }
    }

    /// <summary>Writes one channel at a fixed byte stride.</summary>
    /// <param name="channel">The selected row of samples.</param>
    /// <param name="destination">The output starting at this channel's first byte.</param>
    /// <param name="stride">The byte distance between adjacent output samples.</param>
    /// <param name="token">Cancels copying the row.</param>
    internal static void WriteSingle(Jpeg2000RowChannel channel, Span<byte> destination, int stride, CancellationToken token)
    {
        if (stride == 1 && Vector128.IsHardwareAccelerated && channel.Maximum is byte.MaxValue or ushort.MaxValue
            && channel.Palette.IsEmpty && channel.IsContiguous(destination.Length))
        {
            Jpeg2000DirectRows.WriteGray(channel, destination, token);
            return;
        }

        var width = ((destination.Length - 1) / stride) + 1;
        if (channel.IsContiguous(width))
        {
            WriteConsecutive(channel, destination, stride, width, token);
            return;
        }

        if (channel.IsRegistered)
        {
            WriteRegistered(channel, destination, stride, width, token);
            return;
        }

        WriteRuns(channel, destination, stride, width, token);
    }

    /// <summary>Resamples grayscale once and writes all four packed lanes together.</summary>
    /// <param name="channel">The registered grayscale channel.</param>
    /// <param name="destination">The exact packed RGBA row.</param>
    /// <param name="token">Cancels resampling.</param>
    internal static void WriteRegisteredGrayRedGreenBlueAlpha(Jpeg2000RowChannel channel, Span<byte> destination, CancellationToken token)
    {
        const uint GrayLanes = 0x00010101;
        const uint OpaqueAlpha = 0xFF000000;
        var maximum = channel.Maximum;
        var bias = channel.Bias;
        var width = destination.Length / ImageSize.PixelBytes;
        var cursor = channel.Registration.Begin();
        for (var x = 0; x < width; x++)
        {
            CheckCancellation(x, token);
            var code = channel.ReadSample(cursor.Next());
            var gray = Scale((ulong)Math.Clamp(code + bias, 0, maximum), (ulong)maximum);
            BinaryPrimitives.WriteUInt32LittleEndian(destination[(x * ImageSize.PixelBytes)..], OpaqueAlpha | (gray * GrayLanes));
        }
    }

    /// <summary>Writes a mask by comparing each logical channel with the T.801 M.11.7.6 native key.</summary>
    /// <param name="rows">The decoded image and channel metadata.</param>
    /// <param name="y">The selected reference row.</param>
    /// <param name="key">The native key values, or empty for an opaque mask.</param>
    /// <param name="destination">The mask row starting at the first opacity byte.</param>
    /// <param name="stride">The distance between successive opacity bytes.</param>
    /// <param name="token">Cancels comparing samples.</param>
    internal static void WriteKey(Jpeg2000SampleRows rows, int y, ReadOnlySpan<long> key, Span<byte> destination, int stride, CancellationToken token)
    {
        FillKey(destination, stride, key.IsEmpty ? byte.MaxValue : (byte)0);
        if (key.IsEmpty)
        {
            return;
        }

        var width = rows.Size.Width;
        for (var index = 0; index < key.Length; index++)
        {
            var channel = rows.GetChannel(index, y);
            MarkKeyMismatches(channel, key[index], destination, stride, width, token);
        }
    }

    /// <summary>Checks for cancellation at a fixed sample interval.</summary>
    /// <param name="x">The current reference column.</param>
    /// <param name="token">The cancellation token associated with the row.</param>
    internal static void CheckCancellation(int x, CancellationToken token)
    {
        if ((x & CancellationMask) == 0)
        {
            token.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Writes one channel with its associated opacity divided out before byte quantization.</summary>
    /// <param name="channel">The premultiplied colour row.</param>
    /// <param name="alpha">The opacity row in its original precision.</param>
    /// <param name="destination">The output starting at this channel's first byte.</param>
    /// <param name="stride">The byte distance between adjacent output samples.</param>
    /// <param name="token">Cancels copying the row.</param>
    internal static void WriteStraight(Jpeg2000RowChannel channel, Jpeg2000RowChannel alpha, Span<byte> destination, int stride, CancellationToken token)
    {
        var width = ((destination.Length - 1) / stride) + 1;
        var alphaMaximum = (ulong)alpha.Maximum;
        var colorMaximum = (ulong)channel.Maximum;
        if (CanWriteEqualDepth(channel, alpha, width))
        {
            WriteEqualDepth(channel, alpha, destination, stride, width, token);
            return;
        }

        var useWide = colorMaximum > uint.MaxValue || alphaMaximum > ushort.MaxValue;
        for (var x = 0; x < width; x++)
        {
            CheckCancellation(x, token);
            var opacity = alpha.Magnitude(x);
            destination[x * stride] = StraightSample(channel.Magnitude(x), colorMaximum, opacity, alphaMaximum, useWide);
        }
    }

    /// <summary>Initializes a packed or separate opacity row without touching the colour bytes.</summary>
    /// <param name="destination">The row starting at its first opacity byte.</param>
    /// <param name="stride">The distance between successive opacity bytes.</param>
    /// <param name="value">The initial opacity.</param>
    private static void FillKey(Span<byte> destination, int stride, byte value)
    {
        if (stride == 1)
        {
            destination.Fill(value);
            return;
        }

        for (var offset = 0; offset < destination.Length; offset += stride)
        {
            destination[offset] = value;
        }
    }

    /// <summary>Marks nonmatching samples in one logical channel without discarding native precision.</summary>
    /// <param name="channel">The mapped native samples.</param>
    /// <param name="expected">The transparent code for this channel.</param>
    /// <param name="destination">The mask starting at its first opacity byte.</param>
    /// <param name="stride">The byte distance between adjacent opacity samples.</param>
    /// <param name="width">The number of output columns.</param>
    /// <param name="token">Cancels scanning the row.</param>
    private static void MarkKeyMismatches(Jpeg2000RowChannel channel, long expected, Span<byte> destination, int stride, int width, CancellationToken token)
    {
        if (channel.Palette.IsEmpty && channel.IsContiguous(width))
        {
            MarkContiguousKeyMismatches(channel.Samples[..width], (int)expected, destination, stride, token);
            return;
        }

        for (var column = 0; column < width; column++)
        {
            CheckCancellation(column, token);
            if (channel.Read(column) != expected)
            {
                destination[column * stride] = byte.MaxValue;
            }
        }
    }

    /// <summary>Compares direct samples without computing their positions on the reference grid.</summary>
    /// <param name="samples">One native code per output column.</param>
    /// <param name="expected">The transparent code for this channel.</param>
    /// <param name="destination">The mask starting at its first opacity byte.</param>
    /// <param name="stride">The byte distance between adjacent opacity samples.</param>
    /// <param name="token">Cancels scanning the row.</param>
    private static void MarkContiguousKeyMismatches(ReadOnlySpan<int> samples, int expected, Span<byte> destination, int stride, CancellationToken token)
    {
        for (var column = 0; column < samples.Length; column++)
        {
            CheckCancellation(column, token);
            if (samples[column] != expected)
            {
                destination[column * stride] = byte.MaxValue;
            }
        }
    }

    /// <summary>Writes full-resolution samples without recomputing the component grid.</summary>
    /// <param name="channel">The full-resolution row and its optional palette column.</param>
    /// <param name="destination">The output starting at this channel's first byte.</param>
    /// <param name="stride">The byte distance between adjacent output samples.</param>
    /// <param name="width">The number of reference samples.</param>
    /// <param name="token">Cancels copying the row.</param>
    private static void WriteConsecutive(Jpeg2000RowChannel channel, Span<byte> destination, int stride, int width, CancellationToken token)
    {
        var samples = channel.Samples[..width];
        var palette = channel.Palette;
        var last = palette.Length - 1;
        var bias = channel.Bias;
        var maximum = channel.Maximum;
        for (var x = 0; x < samples.Length; x++)
        {
            CheckCancellation(x, token);
            var sample = samples[x];
            var value = palette.IsEmpty ? Math.Clamp(sample + bias, 0, maximum) : palette[Math.Clamp(sample, 0, last)] + bias;
            destination[x * stride] = Scale((ulong)value, (ulong)maximum);
        }
    }

    /// <summary>Maps and scales each native value once for all the reference columns it covers.</summary>
    /// <param name="channel">The channel and its sampling grid.</param>
    /// <param name="destination">The output starting at this channel's first byte.</param>
    /// <param name="stride">The byte distance between adjacent output samples.</param>
    /// <param name="width">The number of reference samples.</param>
    /// <param name="token">Cancels copying the row.</param>
    private static void WriteRuns(Jpeg2000RowChannel channel, Span<byte> destination, int stride, int width, CancellationToken token)
    {
        var column = channel.FirstRun(out var columns);
        var maximum = channel.Maximum;
        var bias = channel.Bias;
        var x = 0;
        while (x < width)
        {
            var limit = x + Math.Min(columns, width - x);
            var magnitude = Math.Clamp(channel.ReadSample(column) + bias, 0, maximum);
            var value = Scale((ulong)magnitude, (ulong)maximum);
            for (; x < limit; x++)
            {
                CheckCancellation(x, token);
                destination[x * stride] = value;
            }

            column++;
            columns = channel.Spacing;
        }
    }

    /// <summary>Checks whether opacity and colour have equal ranges on the same full-resolution grid.</summary>
    /// <param name="channel">The colour row.</param>
    /// <param name="alpha">The opacity row.</param>
    /// <param name="width">The number of pixels to write.</param>
    /// <returns>Whether the colour and opacity ranges cancel exactly in the division.</returns>
    private static bool CanWriteEqualDepth(Jpeg2000RowChannel channel, Jpeg2000RowChannel alpha, int width) =>
        channel.Maximum == alpha.Maximum && channel.Palette.IsEmpty && alpha.Palette.IsEmpty && channel.IsContiguous(width) && alpha.IsContiguous(width);

    /// <summary>Walks the registered positions exactly without dividing to find each sample.</summary>
    /// <param name="channel">The native channel and active registration.</param>
    /// <param name="destination">The output from this channel's first byte.</param>
    /// <param name="stride">The distance between successive output samples.</param>
    /// <param name="width">The number of output pixels.</param>
    /// <param name="token">Cancels copying.</param>
    private static void WriteRegistered(Jpeg2000RowChannel channel, Span<byte> destination, int stride, int width, CancellationToken token)
    {
        if (stride == 1 && Jpeg2000DirectRows.TryWriteRegisteredGray(channel, destination, token))
        {
            return;
        }

        var maximum = channel.Maximum;
        var bias = channel.Bias;
        var cursor = channel.Registration.Begin();
        for (var x = 0; x < width; x++)
        {
            CheckCancellation(x, token);
            var code = channel.ReadSample(cursor.Next());
            destination[x * stride] = Scale((ulong)Math.Clamp(code + bias, 0, maximum), (ulong)maximum);
        }
    }

    /// <summary>Divides full-resolution samples of equal depth without scaling either range first.</summary>
    /// <param name="channel">The premultiplied colour row.</param>
    /// <param name="alpha">The opacity row.</param>
    /// <param name="destination">The output starting at this channel's first byte.</param>
    /// <param name="stride">The byte distance between adjacent samples.</param>
    /// <param name="width">The number of pixels to write.</param>
    /// <param name="token">Cancels copying the row.</param>
    private static void WriteEqualDepth(Jpeg2000RowChannel channel, Jpeg2000RowChannel alpha, Span<byte> destination, int stride, int width, CancellationToken token)
    {
        var colors = channel.Samples[..width];
        var opacities = alpha.Samples[..width];
        var maximum = channel.Maximum;
        var colorBias = channel.Bias;
        var alphaBias = alpha.Bias;
        for (var x = 0; x < colors.Length; x++)
        {
            CheckCancellation(x, token);
            var opacity = (uint)Math.Clamp(opacities[x] + alphaBias, 0, maximum);
            if (opacity == 0)
            {
                destination[x * stride] = 0;
                continue;
            }

            var color = (uint)Math.Clamp(colors[x] + colorBias, 0, maximum);
            destination[x * stride] = color >= opacity ? byte.MaxValue : (byte)(((color * byte.MaxValue) + (opacity >> 1)) / opacity);
        }
    }

    /// <summary>Rounds an unsigned sample to the nearest byte.</summary>
    /// <param name="value">The unsigned value.</param>
    /// <param name="maximum">The highest value in the sample range.</param>
    /// <returns>The normalized byte.</returns>
    private static byte Scale(ulong value, ulong maximum) => maximum == byte.MaxValue ? (byte)value : (byte)(((value * byte.MaxValue) + (maximum >> 1)) / maximum);

    /// <summary>Normalizes associated opacity at native precision, including palette values wider than 32 bits.</summary>
    /// <param name="color">The premultiplied colour magnitude.</param>
    /// <param name="colorMaximum">The colour magnitude range.</param>
    /// <param name="opacity">The opacity magnitude.</param>
    /// <param name="opacityMaximum">The opacity magnitude range.</param>
    /// <param name="useWide">Whether products may exceed 64 bits.</param>
    /// <returns>A straight colour byte, or black at zero opacity.</returns>
    private static byte StraightSample(ulong color, ulong colorMaximum, ulong opacity, ulong opacityMaximum, bool useWide)
    {
        if (opacity == 0)
        {
            return 0;
        }

        if (useWide)
        {
            var wideDivisor = (UInt128)colorMaximum * opacity;
            var wideNumerator = (UInt128)color * opacityMaximum;
            return wideNumerator >= wideDivisor ? byte.MaxValue : (byte)(((wideNumerator * byte.MaxValue) + (wideDivisor >> 1)) / wideDivisor);
        }

        var divisor = colorMaximum * opacity;
        var numerator = color * opacityMaximum;
        return numerator >= divisor ? byte.MaxValue : (byte)(((numerator * byte.MaxValue) + (divisor >> 1)) / divisor);
    }
}
