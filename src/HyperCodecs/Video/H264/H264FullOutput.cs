// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Turns decoded frames into the pictures a decoder hands out: the visible part of the frame, with byte or 16-bit samples.</summary>
internal static class H264FullOutput
{
    /// <summary>The bits of a byte sample.</summary>
    private const int ByteBits = 8;

    /// <summary>Makes a picture for a frame.</summary>
    /// <param name="frame">The decoded frame.</param>
    /// <param name="rent">Gets a picture of a size, chroma layout and precision to fill.</param>
    /// <returns>The picture.</returns>
    internal static VideoFrame Convert(H264FullFrame frame, Func<int, int, double, int, int, int, VideoFrame> rent)
    {
        var sequenceParameterSet = RequiredState.Value(frame.SequenceParameterSet);
        var width = (sequenceParameterSet.WidthInMacroblocks * H264Picture.LumaSize) - (sequenceParameterSet.CropUnitX * (sequenceParameterSet.Crop.Left + sequenceParameterSet.Crop.Right));
        var height = (sequenceParameterSet.HeightInMacroblocks * H264Picture.LumaSize) - (sequenceParameterSet.CropUnitY * (sequenceParameterSet.Crop.Top + sequenceParameterSet.Crop.Bottom));
        var hasChroma = sequenceParameterSet.ChromaFormat != 0;
        var bits = hasChroma ? Math.Max(sequenceParameterSet.BitDepthLuma, sequenceParameterSet.BitDepthChroma) : sequenceParameterSet.BitDepthLuma;
        var shiftX = hasChroma ? sequenceParameterSet.ChromaWidthDivisor - 1 : 1;
        var shiftY = hasChroma ? sequenceParameterSet.ChromaHeightDivisor - 1 : 1;
        var video = rent(width, height, frame.Time, shiftX, shiftY, bits);
        var left = sequenceParameterSet.CropUnitX * sequenceParameterSet.Crop.Left;
        var top = sequenceParameterSet.CropUnitY * sequenceParameterSet.Crop.Top;
        var window = new H264FullArea(left, top, width, height);
        if (bits <= ByteBits)
        {
            CopyBytes(frame.Plane(0), frame.PlaneWidth(0), window, video.Y);
        }
        else
        {
            CopyWords(frame.Plane(0), frame.PlaneWidth(0), window, video.Y16);
        }

        if (hasChroma)
        {
            CopyChroma(frame, video, new(left >> shiftX, top >> shiftY, video.ChromaWidth, video.ChromaHeight), bits);
        }
        else
        {
            FillNeutral(video, bits);
        }

        return video;
    }

    /// <summary>Gives a picture without chroma the neutral chroma of a grey picture.</summary>
    /// <param name="video">The picture.</param>
    /// <param name="bits">The bits of a sample.</param>
    private static void FillNeutral(VideoFrame video, int bits)
    {
        var neutral = 1 << (bits - 1);
        if (bits <= ByteBits)
        {
            video.U.AsSpan().Fill((byte)neutral);
            video.V.AsSpan().Fill((byte)neutral);
            return;
        }

        video.U16.AsSpan().Fill((ushort)neutral);
        video.V16.AsSpan().Fill((ushort)neutral);
    }

    /// <summary>Copies the two chroma planes of a frame into a picture.</summary>
    /// <param name="frame">The decoded frame.</param>
    /// <param name="video">The picture.</param>
    /// <param name="window">The visible part of a chroma plane.</param>
    /// <param name="bits">The bits of a sample.</param>
    private static void CopyChroma(H264FullFrame frame, VideoFrame video, H264FullArea window, int bits)
    {
        for (var plane = 1; plane < H264FullFrame.PlaneCount; plane++)
        {
            if (bits <= ByteBits)
            {
                CopyBytes(frame.Plane(plane), frame.PlaneWidth(plane), window, plane == 1 ? video.U : video.V);
            }
            else
            {
                CopyWords(frame.Plane(plane), frame.PlaneWidth(plane), window, plane == 1 ? video.U16 : video.V16);
            }
        }
    }

    /// <summary>Copies a window of a plane into byte samples.</summary>
    /// <param name="source">The decoded plane.</param>
    /// <param name="stride">The width of the decoded plane.</param>
    /// <param name="window">The window.</param>
    /// <param name="destination">Receives the samples.</param>
    private static void CopyBytes(ushort[] source, int stride, H264FullArea window, byte[] destination)
    {
        for (var row = 0; row < window.Height; row++)
        {
            var line = source.AsSpan(((window.Y + row) * stride) + window.X, window.Width);
            var target = destination.AsSpan(row * window.Width, window.Width);
            for (var column = 0; column < window.Width; column++)
            {
                target[column] = (byte)line[column];
            }
        }
    }

    /// <summary>Copies a window of a plane into 16-bit samples.</summary>
    /// <param name="source">The decoded plane.</param>
    /// <param name="stride">The width of the decoded plane.</param>
    /// <param name="window">The window.</param>
    /// <param name="destination">Receives the samples.</param>
    private static void CopyWords(ushort[] source, int stride, H264FullArea window, ushort[] destination)
    {
        for (var row = 0; row < window.Height; row++)
        {
            source.AsSpan(((window.Y + row) * stride) + window.X, window.Width).CopyTo(destination.AsSpan(row * window.Width, window.Width));
        }
    }
}
