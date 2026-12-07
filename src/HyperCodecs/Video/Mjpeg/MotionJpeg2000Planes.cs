// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using HyperCodecs.Images.Jpeg;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Mjpeg;

/// <summary>Maps native JPEG 2000 components to the video frame's luma and chroma planes.</summary>
internal static class MotionJpeg2000Planes
{
    /// <summary>The component count of RGB and YCbCr video.</summary>
    private const int ColorPlanes = 3;

    /// <summary>The second chroma or third RGB plane index.</summary>
    private const int Third = ColorPlanes - 1;

    /// <summary>The largest chroma shift represented by the video decoders.</summary>
    private const int MaximumShift = 2;

    /// <summary>The Motion JPEG 2000 YPbPr colour enumeration.</summary>
    private const uint VideoYcc = 22;

    /// <summary>The number of fractional bits in the RGB to BT.601 full-range conversion.</summary>
    private const int CoefficientBits = 16;

    /// <summary>Rounds the fixed-point conversion to the nearest native sample.</summary>
    private const int Round = 1 << (CoefficientBits - 1);

    /// <summary>The callback that copies bounded component rows directly into reusable video planes.</summary>
    private static readonly Jpeg2000PlanarRowHandler<NativeRowOutput> PlaceRow = WriteNativeRow;

    /// <summary>Derives the unsigned sample precision and compatible chroma layout.</summary>
    /// <param name="planes">The native JPEG 2000 component layout.</param>
    /// <param name="color">The enumerated source colour space, or zero if absent.</param>
    /// <returns>The format of the frame to reconstruct.</returns>
    /// <exception cref="NotSupportedException">The sample uses unsupported precision or colour planes.</exception>
    internal static MotionJpeg2000Layout GetLayout(ReadOnlySpan<Jpeg2000ComponentPlane> planes, uint color)
    {
        var first = planes[0];
        if (first.HorizontalSampling != 1 || first.VerticalSampling != 1)
        {
            throw new NotSupportedException("Motion JPEG 2000 video requires a full-resolution first plane.");
        }

        return planes.Length switch
        {
            1 when color is 0 or (uint)Jpeg2000ColorSpace.Grayscale => new(Precision(planes), 1, 1, false),
            ColorPlanes => GetColorLayout(planes, color),
            _ => throw new NotSupportedException("Motion JPEG 2000 video requires grayscale, RGB, or YCbCr components."),
        };
    }

    /// <summary>Decodes native grayscale or YCbCr rows directly into the video frame.</summary>
    /// <param name="source">The complete JPEG 2000 codestream.</param>
    /// <param name="output">The frame and rows to fill.</param>
    /// <param name="planes">The native component descriptions and reference-grid origin.</param>
    /// <param name="token">Cancels sample reconstruction.</param>
    internal static void WriteNative(ReadOnlySpan<byte> source, JpegVideoOutput output, ReadOnlySpan<Jpeg2000ComponentPlane> planes, CancellationToken token)
    {
        var state = new NativeRowOutput(output, planes[0].Left, planes[0].Top);
        _ = Jpeg2000Decoder.DecodePlanarRows(source, 0, PlaceRow, ref state, token);
        if (planes.Length != 1)
        {
            return;
        }

        var frame = output.Frame!;
        var blue = GetPlane(frame, 1);
        var red = GetPlane(frame, Third);
        var level = 1 << (frame.BitsPerSample - 1);
        for (var row = output.FirstRow; row < frame.ChromaHeight; row += output.RowStep)
        {
            token.ThrowIfCancellationRequested();
            blue.Fill(row * frame.ChromaWidth, frame.ChromaWidth, level);
            red.Fill(row * frame.ChromaWidth, frame.ChromaWidth, level);
        }
    }

    /// <summary>Converts full-resolution sRGB into full-range BT.601 YCbCr at the video's native depth.</summary>
    /// <param name="output">The destination picture and field's assigned rows.</param>
    /// <param name="planes">The three source component layouts.</param>
    /// <param name="samples">The concatenated native component samples.</param>
    /// <param name="token">Cancels colour conversion.</param>
    internal static void WriteRgb(in JpegVideoOutput output, ReadOnlySpan<Jpeg2000ComponentPlane> planes, ReadOnlySpan<int> samples, CancellationToken token)
    {
        var frame = output.Frame!;
        var firstRow = output.FirstRow;
        var rowStep = output.RowStep;
        var luma = GetPlane(frame, 0);
        var cb = GetPlane(frame, 1);
        var cr = GetPlane(frame, Third);
        var bits = frame.BitsPerSample;
        var maximum = (1 << bits) - 1;
        var center = 1 << (bits - 1);
        for (var row = firstRow; row < frame.Height; row += rowStep)
        {
            token.ThrowIfCancellationRequested();
            var sourceOffset = ((row - firstRow) / rowStep) * frame.Width;
            var destinationOffset = row * frame.Width;
            for (var column = 0; column < frame.Width; column++)
            {
                var index = sourceOffset + column;
                var r = ReadSample(samples[planes[0].SampleOffset + index], planes[0].Precision, bits);
                var g = ReadSample(samples[planes[1].SampleOffset + index], planes[1].Precision, bits);
                var b = ReadSample(samples[planes[Third].SampleOffset + index], planes[Third].Precision, bits);
                WriteRgbSample(luma, cb, cr, destinationOffset + column, new(r, g, b), new(center, maximum));
            }
        }
    }

    /// <summary>Finds the largest supported bit depth for the frame's shared video precision.</summary>
    /// <param name="planes">The component descriptors.</param>
    /// <returns>The sample precision, from eight to sixteen bits.</returns>
    /// <exception cref="NotSupportedException">A component exceeds the video frame precision.</exception>
    private static int Precision(ReadOnlySpan<Jpeg2000ComponentPlane> planes)
    {
        var bits = VideoFrame.ByteSampleBits;
        foreach (ref readonly var plane in planes)
        {
            bits = Math.Max(bits, plane.Precision.Bits);
        }

        return bits <= Jpeg2000SamplePrecision.WordBits
            ? bits
            : throw new NotSupportedException("Motion JPEG 2000 video samples cannot exceed sixteen bits.");
    }

    /// <summary>Checks the colour interpretation and chooses native or expanded chroma.</summary>
    /// <param name="planes">The three component descriptors.</param>
    /// <param name="color">The enumerated source colour space.</param>
    /// <returns>The sample depth, layout and colour transform.</returns>
    /// <exception cref="NotSupportedException">The colour space or sampling is unsupported.</exception>
    private static MotionJpeg2000Layout GetColorLayout(ReadOnlySpan<Jpeg2000ComponentPlane> planes, uint color)
    {
        var blue = planes[1];
        var red = planes[Third];
        ValidatePlane(blue);
        ValidatePlane(red);
        var samplingMatches = blue.HorizontalSampling == red.HorizontalSampling && blue.VerticalSampling == red.VerticalSampling;
        var unitSampling = samplingMatches && blue is { HorizontalSampling: 1, VerticalSampling: 1 };
        var rgb = ReadRgb(color, unitSampling);
        var bits = Precision(planes);
        var origin = planes[0];
        return samplingMatches ? new(bits, Shift(blue.HorizontalSampling, origin.Left), Shift(blue.VerticalSampling, origin.Top), rgb) : new(bits, 0, 0, rgb);
    }

    /// <summary>Checks that a chroma component contains native samples.</summary>
    /// <param name="plane">The component to validate.</param>
    /// <exception cref="NotSupportedException">The chroma plane is empty.</exception>
    private static void ValidatePlane(in Jpeg2000ComponentPlane plane)
    {
        if (plane.Size.Width == 0 || plane.Size.Height == 0)
        {
            throw new NotSupportedException("Motion JPEG 2000 video requires nonempty chroma planes.");
        }
    }

    /// <summary>Finds the colour interpretation of three source planes.</summary>
    /// <param name="color">The enumerated source colour space.</param>
    /// <param name="unitSampling">Whether all three planes are full resolution.</param>
    /// <returns>Whether the planes are RGB.</returns>
    /// <exception cref="NotSupportedException">The colour space or RGB sampling is unsupported.</exception>
    private static bool ReadRgb(uint color, bool unitSampling) => color switch
    {
        0 => unitSampling,
        (uint)Jpeg2000ColorSpace.Srgb when unitSampling => true,
        (uint)Jpeg2000ColorSpace.Sycc or VideoYcc => false,
        _ => throw new NotSupportedException("The Motion JPEG 2000 colour space or RGB sampling is unsupported."),
    };

    /// <summary>Preserves subsampling only when the grid starts on the native sample lattice.</summary>
    /// <param name="spacing">The sampling interval in reference-grid pixels.</param>
    /// <param name="origin">The reference-grid origin on this axis.</param>
    /// <returns>The corresponding shift, or zero for other sampling ratios.</returns>
    private static int Shift(int spacing, uint origin) => spacing <= 1 << MaximumShift && BitOperations.IsPow2(spacing) && (origin & ((uint)spacing - 1)) == 0
        ? BitOperations.Log2((uint)spacing)
        : 0;

    /// <summary>Places a borrowed native row in the video frame, expanding chroma samples where needed.</summary>
    /// <param name="row">The tile-component row in reference-grid coordinates.</param>
    /// <param name="state">The video destination and absolute codestream origin.</param>
    /// <param name="token">Cancels row copying.</param>
    private static void WriteNativeRow(scoped Jpeg2000PlanarRow row, scoped ref NativeRowOutput state, CancellationToken token)
    {
        var output = state.Output;
        var frame = output.Frame!;
        var luma = row.Component == 0;
        var width = luma ? frame.Width : frame.ChromaWidth;
        var height = luma ? frame.Height : frame.ChromaHeight;
        var horizontalShift = luma ? 0 : frame.HorizontalChromaShift;
        var verticalShift = luma ? 0 : frame.VerticalChromaShift;
        var horizontal = row.Plane.HorizontalSampling >> horizontalShift;
        var vertical = row.Plane.VerticalSampling >> verticalShift;
        var left = RelativeSample(row.Plane.Left, state.Left, row.Plane.HorizontalSampling, horizontalShift);
        var top = RelativeSample(row.Row, state.Top, row.Plane.VerticalSampling, verticalShift);
        var first = output.FirstRow + (top * output.RowStep);
        var end = Math.Min(height, first + (vertical * output.RowStep));
        if (top < vertical)
        {
            first = output.FirstRow;
        }

        var target = GetPlane(frame, row.Component);
        for (var y = first; y < end; y += output.RowStep)
        {
            token.ThrowIfCancellationRequested();
            CopyNative(row, target, y * width, left, width, horizontal, frame.BitsPerSample);
        }
    }

    /// <summary>Maps an absolute component coordinate to a movie plane with a zero-based origin.</summary>
    /// <param name="coordinate">The component's absolute sample index.</param>
    /// <param name="origin">The picture or field's origin in the reference grid.</param>
    /// <param name="spacing">The native component sample interval.</param>
    /// <param name="targetShift">The destination plane's subsampling exponent.</param>
    /// <returns>The destination position of the native sample.</returns>
    private static int RelativeSample(uint coordinate, uint origin, int spacing, int targetShift) => (int)((((long)coordinate * spacing) - origin) >> targetShift);

    /// <summary>Copies one tile-row span to the output, clipping it at the visible right edge.</summary>
    /// <param name="row">The source row and its native sample precision.</param>
    /// <param name="target">The destination video plane.</param>
    /// <param name="offset">The start of the output scan line.</param>
    /// <param name="left">The visible start of this part of the row.</param>
    /// <param name="width">The output plane width.</param>
    /// <param name="spacing">How many output positions are covered by each native sample.</param>
    /// <param name="bits">The destination precision.</param>
    private static void CopyNative(scoped Jpeg2000PlanarRow row, scoped Plane target, int offset, int left, int width, int spacing, int bits)
    {
        if (spacing == 1)
        {
            for (var x = 0; x < row.Samples.Length; x++)
            {
                target.Write(offset + left + x, ReadSample(row.Samples[x], row.Plane.Precision, bits));
            }

            return;
        }

        if (left > 0 && left < spacing)
        {
            target.Fill(offset, left, ReadSample(row.Samples[0], row.Plane.Precision, bits));
        }

        foreach (var sample in row.Samples)
        {
            var count = Math.Min(width - left, spacing);
            target.Fill(offset + left, count, ReadSample(sample, row.Plane.Precision, bits));
            left += count;
        }
    }

    /// <summary>Normalizes the source component into the frame's unsigned sample precision.</summary>
    /// <param name="value">The reconstructed sample in source units.</param>
    /// <param name="precision">The source bit depth and signedness.</param>
    /// <param name="bits">The output bit depth.</param>
    /// <returns>The unsigned sample in output units.</returns>
    private static int ReadSample(int value, Jpeg2000SamplePrecision precision, int bits)
    {
        var sample = value + (precision.Signed ? precision.Midpoint : 0);
        return precision.Bits == bits ? sample : (int)((((long)sample * ((1 << bits) - 1)) + (precision.Maximum >> 1)) / precision.Maximum);
    }

    /// <summary>Writes a pixel using the full-range BT.601 coefficient matrix with nearest rounding.</summary>
    /// <param name="luma">The luma plane.</param>
    /// <param name="cb">The blue-difference plane.</param>
    /// <param name="cr">The red-difference plane.</param>
    /// <param name="index">The location within the output plane.</param>
    /// <param name="rgb">The source components.</param>
    /// <param name="range">The chroma midpoint and upper sample bound.</param>
    private static void WriteRgbSample(Plane luma, Plane cb, Plane cr, int index, Rgb rgb, SampleRange range)
    {
        const int Yr = 19_595;
        const int Yg = 38_470;
        const int Yb = 7_471;
        const int Cbr = -11_058;
        const int Cbg = -21_710;
        const int Cbb = 32_768;
        const int Crr = 32_768;
        const int Crg = -27_439;
        const int Crb = -5_329;
        var (r, g, b) = rgb;
        luma.Write(index, (int)(((Yr * (long)r) + (Yg * (long)g) + (Yb * (long)b) + Round) >> CoefficientBits));
        cb.Write(index, Math.Clamp(range.Center + (int)(((Cbr * (long)r) + (Cbg * (long)g) + (Cbb * (long)b) + Round) >> CoefficientBits), 0, range.Maximum));
        cr.Write(index, Math.Clamp(range.Center + (int)(((Crr * (long)r) + (Crg * (long)g) + (Crb * (long)b) + Round) >> CoefficientBits), 0, range.Maximum));
    }

    /// <summary>Gets one output plane in its byte or word representation.</summary>
    /// <param name="frame">The destination picture.</param>
    /// <param name="component">The luma, blue-difference or red-difference index.</param>
    /// <returns>A view of the plane's writable samples.</returns>
    private static Plane GetPlane(VideoFrame frame, int component) => component switch
    {
        0 => new(frame.Y, frame.Y16),
        1 => new(frame.U, frame.U16),
        _ => new(frame.V, frame.V16),
    };

    /// <summary>Stores reconstructed video bytes or words.</summary>
    /// <param name="bytes">The writable samples for up to eight bits.</param>
    /// <param name="words">The writable samples for higher bit depths.</param>
    private readonly ref struct Plane(Span<byte> bytes, Span<ushort> words)
    {
        /// <summary>The plane's byte representation.</summary>
        private readonly Span<byte> _bytes = bytes;

        /// <summary>The plane's sixteen-bit representation.</summary>
        private readonly Span<ushort> _words = words;

        /// <summary>Writes one unsigned sample.</summary>
        /// <param name="index">The location in the plane.</param>
        /// <param name="value">The native output value.</param>
        internal void Write(int index, int value)
        {
            if (_words.IsEmpty)
            {
                _bytes[index] = (byte)value;
            }
            else
            {
                _words[index] = (ushort)value;
            }
        }

        /// <summary>Sets a contiguous run of samples to one value.</summary>
        /// <param name="index">The first sample position.</param>
        /// <param name="count">The number of samples to set.</param>
        /// <param name="value">The unsigned sample in the output representation.</param>
        internal void Fill(int index, int count, int value)
        {
            if (_words.IsEmpty)
            {
                _bytes.Slice(index, count).Fill((byte)value);
            }
            else
            {
                _words.Slice(index, count).Fill((ushort)value);
            }
        }
    }

    /// <summary>The three sRGB channel values of one pixel.</summary>
    /// <param name="Red">The red sample.</param>
    /// <param name="Green">The green sample.</param>
    /// <param name="Blue">The blue sample.</param>
    private readonly record struct Rgb(int Red, int Green, int Blue);

    /// <summary>The unsigned output level range for conversion.</summary>
    /// <param name="Center">The neutral chroma value.</param>
    /// <param name="Maximum">The highest output level.</param>
    private readonly record struct SampleRange(int Center, int Maximum);

    /// <summary>The output field and the source coordinates of its first visible pixel.</summary>
    /// <param name="Output">The video field placement.</param>
    /// <param name="Left">The reference-grid horizontal origin.</param>
    /// <param name="Top">The reference-grid vertical origin.</param>
    private readonly record struct NativeRowOutput(JpegVideoOutput Output, uint Left, uint Top);
}
