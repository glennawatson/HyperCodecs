// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs;

/// <summary>One decoded picture with planar Y, Cb and Cr samples.</summary>
[DebuggerDisplay("VideoFrame: {Width}x{Height} at {Time} s")]
public sealed class VideoFrame
{
    /// <summary>The number of bits in a byte sample plane.</summary>
    internal const int ByteSampleBits = 8;

    /// <summary>Initializes a new instance of the <see cref="VideoFrame"/> class in 4:2:0 layout.</summary>
    /// <param name="width">The width in pixels.</param>
    /// <param name="height">The height in pixels.</param>
    /// <param name="time">When the picture is shown, in seconds.</param>
    public VideoFrame(int width, int height, double time)
        : this(width, height, time, 1, 1, ByteSampleBits)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="VideoFrame"/> class with byte samples and its source chroma layout.</summary>
    /// <param name="width">The luma width.</param>
    /// <param name="height">The luma height.</param>
    /// <param name="time">When the picture is shown, in seconds.</param>
    /// <param name="horizontalShift">The log base 2 of the horizontal subsampling.</param>
    /// <param name="verticalShift">The log base 2 of the vertical subsampling.</param>
    internal VideoFrame(int width, int height, double time, int horizontalShift, int verticalShift)
        : this(width, height, time, horizontalShift, verticalShift, ByteSampleBits)
    {
    }

    /// <summary>Initializes a new instance of the <see cref="VideoFrame"/> class with the source chroma layout.</summary>
    /// <param name="width">The luma width.</param>
    /// <param name="height">The luma height.</param>
    /// <param name="time">When the picture is shown, in seconds.</param>
    /// <param name="horizontalShift">The log base 2 of the horizontal subsampling.</param>
    /// <param name="verticalShift">The log base 2 of the vertical subsampling.</param>
    /// <param name="bitsPerSample">The precision of each sample.</param>
    internal VideoFrame(int width, int height, double time, int horizontalShift, int verticalShift, int bitsPerSample)
    {
        Width = width;
        Height = height;
        Time = time;
        BitsPerSample = bitsPerSample;
        HorizontalChromaShift = horizontalShift;
        VerticalChromaShift = verticalShift;
        ChromaWidth = ((width - 1) >> horizontalShift) + 1;
        ChromaHeight = ((height - 1) >> verticalShift) + 1;
        if (bitsPerSample <= ByteSampleBits)
        {
            Y = new byte[width * height];
            U = new byte[ChromaWidth * ChromaHeight];
            V = new byte[ChromaWidth * ChromaHeight];
        }
        else
        {
            Y16 = new ushort[width * height];
            U16 = new ushort[ChromaWidth * ChromaHeight];
            V16 = new ushort[ChromaWidth * ChromaHeight];
        }
    }

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the width of the colour planes in samples.</summary>
    public int ChromaWidth { get; }

    /// <summary>Gets the height of the colour planes in samples.</summary>
    public int ChromaHeight { get; }

    /// <summary>Gets or sets when the picture is shown, in seconds.</summary>
    public double Time { get; set; }

    /// <summary>Gets the width of a sample relative to its height, or the default when unspecified.</summary>
    public VideoSampleAspectRatio SampleAspectRatio { get; internal set; }

    /// <summary>Gets the precision of each stored sample.</summary>
    public int BitsPerSample { get; }

    /// <summary>Gets the packed byte luma plane, or an empty array for a higher-precision picture.</summary>
    public byte[] Y { get; } = [];

    /// <summary>Gets the packed byte Cb plane, or an empty array for a higher-precision picture.</summary>
    public byte[] U { get; } = [];

    /// <summary>Gets the packed byte Cr plane, or an empty array for a higher-precision picture.</summary>
    public byte[] V { get; } = [];

    /// <summary>Gets the packed high-precision luma plane, or an empty array for a byte picture.</summary>
    public ushort[] Y16 { get; } = [];

    /// <summary>Gets the packed high-precision Cb plane, or an empty array for a byte picture.</summary>
    public ushort[] U16 { get; } = [];

    /// <summary>Gets the packed high-precision Cr plane, or an empty array for a byte picture.</summary>
    public ushort[] V16 { get; } = [];

    /// <summary>Gets the packed byte opacity plane, the size of the luma plane, from 0 for transparent to 255 for opaque; or an empty array when the picture has no alpha.</summary>
    public byte[] Alpha { get; private set; } = [];

    /// <summary>Gets the log base 2 of the horizontal chroma subsampling.</summary>
    internal int HorizontalChromaShift { get; }

    /// <summary>Gets the log base 2 of the vertical chroma subsampling.</summary>
    internal int VerticalChromaShift { get; }

    /// <summary>Gets or sets what a decoder is still doing to fill the frame, or <see langword="null"/> when the frame is complete.</summary>
    internal object? Pending { get; set; }

    /// <summary>Gives the picture a byte alpha plane the size of its luma plane, or removes it.</summary>
    /// <param name="hasAlpha">Whether the picture has an alpha plane.</param>
    internal void SetAlpha(bool hasAlpha)
    {
        var length = hasAlpha ? Width * Height : 0;
        if (Alpha.Length != length)
        {
            Alpha = length == 0 ? [] : new byte[length];
        }
    }
}
