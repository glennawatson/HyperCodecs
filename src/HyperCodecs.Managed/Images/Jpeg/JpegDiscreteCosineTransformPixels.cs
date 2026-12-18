// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Compat;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Transforms coefficient planes and expands them to the frame's sample grid.</summary>
/// <param name="coefficients">The padded frame coefficient planes.</param>
/// <param name="tables">The quantisation table latched for each component.</param>
/// <param name="components">The component sampling geometry.</param>
/// <param name="sampling">The maximum sampling factors in the frame.</param>
/// <param name="header">The frame dimensions and precision.</param>
internal readonly ref struct JpegDiscreteCosineTransformPixels(
    ReadOnlySpan<int> coefficients,
    ReadOnlySpan<ushort> tables,
    ReadOnlySpan<JpegComponent> components,
    ImageSize sampling,
    in JpegHeader header)
{
    /// <summary>The padded coefficient planes.</summary>
    private readonly ReadOnlySpan<int> _coefficients = coefficients;

    /// <summary>The quantisation table latched for each component.</summary>
    private readonly ReadOnlySpan<ushort> _tables = tables;

    /// <summary>The component geometry in frame order.</summary>
    private readonly ReadOnlySpan<JpegComponent> _components = components;

    /// <summary>The full frame sample dimensions.</summary>
    private readonly ImageSize _size = header.Size;

    /// <summary>The original sample precision.</summary>
    private readonly int _precision = header.Precision;

    /// <summary>Writes the component planes in frame order.</summary>
    /// <param name="output">The destination for all sample planes.</param>
    /// <param name="video">The destination when writing separate video planes.</param>
    /// <param name="cancellationToken">Cancels transform and expansion.</param>
    internal void Write(Span<byte> output, in JpegVideoOutput video, CancellationToken cancellationToken)
    {
        var planeLength = _size.Width * _size.Height;
        var workspace = ArrayPool<byte>.Shared.Rent(GetStripLength(video));
        try
        {
            for (var index = 0; index < _components.Length; index++)
            {
                ref readonly var component = ref _components[index];
                var table = _tables.Slice(index * JpegDiscreteCosineTransformOrder.Coefficients, JpegDiscreteCosineTransformOrder.Coefficients);
                var geometry = GetGeometry(index, video);
                var target = video.Frame is { } frame
                    ? VideoPlane(frame, index)[(video.FirstRow * geometry.Size.Width)..]
                    : output.Slice(index * planeLength, planeLength);
                WritePlane(component, table, workspace, target, geometry, cancellationToken);
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(workspace);
        }
    }

    /// <summary>Gets the sample array for the corresponding YCbCr component.</summary>
    /// <param name="video">The video frame to fill.</param>
    /// <param name="index">The component index in JPEG frame order.</param>
    /// <returns>The matching video plane.</returns>
    private static Span<byte> VideoPlane(VideoFrame video, int index) => index switch
    {
        0 => video.Y,
        1 => video.U,
        _ => video.V,
    };

    /// <summary>Copies a full-width row or expands a subsampled row horizontally.</summary>
    /// <param name="source">The native component row.</param>
    /// <param name="destination">The expanded row.</param>
    /// <param name="factor">The component's horizontal sampling factor.</param>
    /// <param name="maximum">The frame's maximum horizontal sampling factor.</param>
    private static void ExpandRow(ReadOnlySpan<byte> source, Span<byte> destination, int factor, int maximum)
    {
        if (factor == maximum)
        {
            source[..destination.Length].CopyTo(destination);
            return;
        }

        if (maximum == factor + factor)
        {
            DoubleRow(source, destination);
            return;
        }

        for (var x = 0; x < destination.Length; x++)
        {
            destination[x] = source[(x * factor) / maximum];
        }
    }

    /// <summary>Duplicates each chroma sample for the common two-to-one horizontal ratio.</summary>
    /// <param name="source">The original samples, including padded columns.</param>
    /// <param name="destination">The exact display width, which may be odd.</param>
    private static void DoubleRow(ReadOnlySpan<byte> source, Span<byte> destination)
    {
        var x = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var width = Vector128<byte>.Count;
            var step = width + width;
            ref var input = ref MemoryMarshal.GetReference(source);
            ref var output = ref MemoryMarshal.GetReference(destination);
            for (; x <= destination.Length - step; x += step)
            {
                var samples = Vector128.LoadUnsafe(ref input, (nuint)(x >> 1));
                VectorZip.LowerBytes(samples, samples).StoreUnsafe(ref output, (nuint)x);
                VectorZip.UpperBytes(samples, samples).StoreUnsafe(ref output, (nuint)(x + width));
            }
        }

        for (; x < destination.Length; x++)
        {
            destination[x] = source[x >> 1];
        }
    }

    /// <summary>Checks whether the component can write whole blocks to the output without a crop or expansion.</summary>
    /// <param name="component">The component plane to write.</param>
    /// <param name="geometry">The visible sample grid.</param>
    /// <returns>Whether every block fits the destination.</returns>
    private static bool FitsDestination(in JpegComponent component, PlaneGeometry geometry) => component.Sampling == geometry.Sampling
        && component.Size.Width * JpegDiscreteCosineTransformOrder.Side == geometry.Size.Width
        && component.Size.Height * JpegDiscreteCosineTransformOrder.Side == geometry.Size.Height;

    /// <summary>Maps native strip rows to the image grid, reusing horizontally expanded rows when repeated.</summary>
    /// <param name="source">One strip of native component samples.</param>
    /// <param name="target">The output sample plane.</param>
    /// <param name="stride">The width of the padded strip.</param>
    /// <param name="factors">The component sampling factors.</param>
    /// <param name="geometry">The visible sample grid.</param>
    /// <param name="top">The index of the strip's first row in the original component.</param>
    /// <param name="cancellationToken">Cancels between output rows.</param>
    private static void ExpandStrip(ReadOnlySpan<byte> source, Span<byte> target, int stride, ImageSize factors, PlaneGeometry geometry, int top, CancellationToken cancellationToken)
    {
        // Invert floor(y * factor / maximum) to find the output rows covered by this strip.
        var first = ((top * geometry.Sampling.Height) + factors.Height - 1) / factors.Height;
        var last = (((top + JpegDiscreteCosineTransformOrder.Side) * geometry.Sampling.Height) + factors.Height - 1) / factors.Height;
        var previous = -1;
        for (var y = first; y < Math.Min(last, geometry.Size.Height); y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var local = ((y * factors.Height) / geometry.Sampling.Height) - top;
            var destination = target.Slice(y * geometry.RowStride, geometry.Size.Width);
            if (local == previous)
            {
                target.Slice((y - 1) * geometry.RowStride, geometry.Size.Width).CopyTo(destination);
                continue;
            }

            ExpandRow(source[(local * stride)..], destination, factors.Width, geometry.Sampling.Width);
            previous = local;
        }
    }

    /// <summary>Finds the largest scratch strip needed by a cropped or subsampled component.</summary>
    /// <param name="video">The video frame, or null for all planes at full size.</param>
    /// <returns>The number of bytes for eight padded rows.</returns>
    private int GetStripLength(in JpegVideoOutput video)
    {
        var length = 0;
        for (var index = 0; index < _components.Length; index++)
        {
            ref readonly var component = ref _components[index];
            if (!FitsDestination(component, GetGeometry(index, video)))
            {
                length = Math.Max(length, component.Size.Width * JpegDiscreteCosineTransformOrder.Coefficients);
            }
        }

        return length;
    }

    /// <summary>Resolves whether a component uses the full grid or the video's native chroma grid.</summary>
    /// <param name="index">The component index in frame order.</param>
    /// <param name="video">The picture and line spacing, or default for full-resolution photo planes.</param>
    /// <returns>The plane's visible dimensions and output sampling factors.</returns>
    private PlaneGeometry GetGeometry(int index, in JpegVideoOutput video)
    {
        if (video.Frame is not { } frame)
        {
            return new(_size, sampling, _size.Width);
        }

        if (index == 0)
        {
            return new(_size, sampling, _size.Width * video.RowStep);
        }

        var height = frame.VerticalChromaShift == 0 ? _size.Height : frame.ChromaHeight;
        var source = _components[index].Sampling;
        var horizontal = frame.HorizontalChromaShift == 0 ? sampling.Width : source.Width;
        var vertical = frame.VerticalChromaShift == 0 ? sampling.Height : source.Height;
        return new(new(frame.ChromaWidth, height), new(horizontal, vertical), frame.ChromaWidth * video.RowStep);
    }

    /// <summary>Uses a single block row of scratch for any component that requires resampling or cropping.</summary>
    /// <param name="component">The coefficient plane layout.</param>
    /// <param name="table">The component's quantisation table.</param>
    /// <param name="workspace">The scratch strip shared across all components.</param>
    /// <param name="target">The exact output plane.</param>
    /// <param name="geometry">The visible sample grid.</param>
    /// <param name="cancellationToken">Cancels between block rows.</param>
    private void WritePlane(in JpegComponent component, ReadOnlySpan<ushort> table, Span<byte> workspace, Span<byte> target, PlaneGeometry geometry, CancellationToken cancellationToken)
    {
        const int Side = JpegDiscreteCosineTransformOrder.Side;
        var direct = FitsDestination(component, geometry);
        var stride = direct ? geometry.RowStride : component.Size.Width * Side;
        for (var row = 0; row < component.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var top = row * Side;
            var strip = direct ? target[(top * stride)..] : workspace;
            TransformStrip(component, table, strip, stride, row);
            if (!direct)
            {
                ExpandStrip(strip, target, stride, component.Sampling, geometry, top, cancellationToken);
            }
        }
    }

    /// <summary>Reconstructs the native samples of one row of discrete cosine transform blocks.</summary>
    /// <param name="component">The coefficient plane layout.</param>
    /// <param name="table">The component's quantisation table.</param>
    /// <param name="target">The native resolution strip.</param>
    /// <param name="stride">The number of samples per padded row.</param>
    /// <param name="row">The block row within the component.</param>
    private void TransformStrip(in JpegComponent component, ReadOnlySpan<ushort> table, Span<byte> target, int stride, int row)
    {
        var firstBlock = component.Offset + (row * component.Stride);
        for (var column = 0; column < component.Size.Width; column++)
        {
            var block = _coefficients.Slice((firstBlock + column) * JpegDiscreteCosineTransformOrder.Coefficients, JpegDiscreteCosineTransformOrder.Coefficients);
            JpegInverseDiscreteCosineTransform.Write(block, table, target[(column * JpegDiscreteCosineTransformOrder.Side)..], stride, _precision);
        }
    }

    /// <summary>Identifies an output plane's grid.</summary>
    /// <param name="Size">The dimensions in visible samples.</param>
    /// <param name="Sampling">The output sampling factors on the coded grid.</param>
    /// <param name="RowStride">The number of bytes between output rows in the plane.</param>
    private readonly record struct PlaneGeometry(ImageSize Size, ImageSize Sampling, int RowStride);
}
