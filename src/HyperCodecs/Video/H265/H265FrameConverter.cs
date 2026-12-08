// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.H265;

/// <summary>Turns a decoded picture into the 8 bit 4:2:0 frame the video player shows: cropped, reduced to 8 bits and, for other chroma formats, resampled.</summary>
internal static class H265FrameConverter
{
    /// <summary>The value of a chroma sample of a monochrome picture.</summary>
    private const byte NeutralChroma = 128;

    /// <summary>The subsampling of the chroma planes of the output frame along each axis.</summary>
    private const int OutputSubsampling = 2;

    /// <summary>The bit depth of the output frame.</summary>
    private const int OutputBits = 8;

    /// <summary>Gets the size of the shown picture.</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <returns>The width and height in luma samples.</returns>
    internal static BlockRect ShownSize(H265SequenceParameterSet sequenceParameterSet) =>
        new(
            sequenceParameterSet.Crop.Left,
            sequenceParameterSet.Crop.Top,
            sequenceParameterSet.Width - sequenceParameterSet.Crop.Left - sequenceParameterSet.Crop.Right,
            sequenceParameterSet.Height - sequenceParameterSet.Crop.Top - sequenceParameterSet.Crop.Bottom);

    /// <summary>Converts a picture.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set the picture was decoded with.</param>
    /// <param name="frame">The frame to fill, of the shown size; every sample is written.</param>
    /// <returns>The frame.</returns>
    internal static VideoFrame Convert(H265Picture picture, H265SequenceParameterSet sequenceParameterSet, VideoFrame frame)
    {
        var shown = ShownSize(sequenceParameterSet);
        var luma = new H265ConvertPlane(picture.Luma, picture.Width, shown, 1, 1, frame.Y, sequenceParameterSet.BitDepthLuma);
        CopyRows(luma);
        if (sequenceParameterSet.ChromaFormat == ChromaSampling.Monochrome)
        {
            Array.Fill(frame.U, NeutralChroma);
            Array.Fill(frame.V, NeutralChroma);
            return frame;
        }

        var horizontalSubsampling = sequenceParameterSet.SubWidthChroma;
        var verticalSubsampling = sequenceParameterSet.SubHeightChroma;
        var area = new BlockRect(shown.X / horizontalSubsampling, shown.Y / verticalSubsampling, frame.ChromaWidth, frame.ChromaHeight);
        var blue = new H265ConvertPlane(
            picture.ChromaBlue,
            picture.ChromaWidth,
            area,
            OutputSubsampling / horizontalSubsampling,
            OutputSubsampling / verticalSubsampling,
            frame.U,
            sequenceParameterSet.BitDepthChroma);
        CopyRows(blue);
        CopyRows(blue with { Plane = picture.ChromaRed, Target = frame.V });
        return frame;
    }

    /// <summary>Copies the rows of an area of a plane, reducing the samples to 8 bits.</summary>
    /// <param name="copy">The plane, the area to copy, its steps and the output.</param>
    private static void CopyRows(in H265ConvertPlane copy)
    {
        var (plane, stride, area, stepX, stepY, target, bitDepth) = copy;
        var shift = bitDepth - OutputBits;
        var round = shift > 0 ? 1 << (shift - 1) : 0;
        for (var row = 0; row < area.Height; row++)
        {
            var source = ((area.Y + (row * stepY)) * stride) + area.X;
            var destination = row * area.Width;
            if (shift == 0 && stepX == 1)
            {
                NarrowRow(plane.AsSpan(source, area.Width), target.AsSpan(destination, area.Width));
                continue;
            }

            for (var column = 0; column < area.Width; column++)
            {
                var value = (plane[source + (column * stepX)] + round) >> shift;
                target[destination + column] = (byte)Math.Min(value, byte.MaxValue);
            }
        }
    }

    /// <summary>Narrows a row of samples that already fit in 8 bits.</summary>
    /// <param name="source">The samples, none above 255.</param>
    /// <param name="target">Receives the bytes; the same length.</param>
    private static void NarrowRow(ReadOnlySpan<ushort> source, Span<byte> target)
    {
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var step = Vector128<ushort>.Count;
            var both = step + step;
            ref var from = ref MemoryMarshal.GetReference(source);
            ref var to = ref MemoryMarshal.GetReference(target);
            for (; index <= source.Length - both; index += both)
            {
                var low = Vector128.LoadUnsafe(ref from, (nuint)index);
                var high = Vector128.LoadUnsafe(ref from, (nuint)(index + step));
                Vector128.Narrow(low, high).StoreUnsafe(ref to, (nuint)index);
            }
        }

        for (; index < source.Length; index++)
        {
            target[index] = (byte)source[index];
        }
    }
}
