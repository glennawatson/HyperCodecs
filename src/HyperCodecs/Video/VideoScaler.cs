// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Video;

/// <summary>
/// Turns decoded pictures into blue, green, red and alpha bytes at one fixed size. The planes are resized first, while they are small,
/// and then converted; a picture that already has the size is converted as it is. The work areas are kept between pictures.
/// </summary>
[DebuggerDisplay("VideoScaler: {Width}x{Height}")]
public sealed class VideoScaler
{
    /// <summary>The smallest side of the target, so the colour planes have a sample.</summary>
    private const int MinimumSide = 2;

    /// <summary>The scaled luma plane.</summary>
    private readonly byte[] _luma;

    /// <summary>The scaled Cb plane.</summary>
    private byte[] _blue;

    /// <summary>The scaled Cr plane.</summary>
    private byte[] _red;

    /// <summary>The resamplers for pictures of the current source size, or <see langword="null"/> before the first picture.</summary>
    private PlaneResamplers? _resamplers;

    /// <summary>The width of the pictures the resamplers were made for.</summary>
    private int _sourceWidth;

    /// <summary>The height of the pictures the resamplers were made for.</summary>
    private int _sourceHeight;

    /// <summary>The source horizontal chroma shift used by the current resamplers.</summary>
    private int _horizontalShift;

    /// <summary>The source vertical chroma shift used by the current resamplers.</summary>
    private int _verticalShift;

    /// <summary>Initializes a new instance of the <see cref="VideoScaler"/> class.</summary>
    /// <param name="width">The width of the converted pictures in pixels, at least 2.</param>
    /// <param name="height">The height of the converted pictures in pixels, at least 2.</param>
    /// <exception cref="ArgumentOutOfRangeException">A side is below 2.</exception>
    public VideoScaler(int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, MinimumSide);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, MinimumSide);
        Width = width;
        Height = height;
        _luma = new byte[width * height];
        _blue = new byte[ColourWidth * ColourHeight];
        _red = new byte[ColourWidth * ColourHeight];
    }

    /// <summary>Gets the width of the converted pictures in pixels.</summary>
    public int Width { get; }

    /// <summary>Gets the height of the converted pictures in pixels.</summary>
    public int Height { get; }

    /// <summary>Gets the bytes in one converted picture.</summary>
    public int ByteCount => Width * Height * sizeof(int);

    /// <summary>Gets the width of the colour planes of the converted pictures.</summary>
    private int ColourWidth => (Width + 1) >> 1;

    /// <summary>Gets the height of the colour planes of the converted pictures.</summary>
    private int ColourHeight => (Height + 1) >> 1;

    /// <summary>Converts a picture to the target size.</summary>
    /// <param name="frame">The decoded picture.</param>
    /// <param name="blueGreenRedAlpha">Receives <see cref="ByteCount"/> bytes: blue, green, red, alpha for each pixel.</param>
    /// <exception cref="ArgumentException"><paramref name="blueGreenRedAlpha"/> is too short.</exception>
    public void Scale(VideoFrame frame, Span<byte> blueGreenRedAlpha)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var matrix = ColorMatrix.For(frame.Height);
        if (frame.Width == Width && frame.Height == Height)
        {
            LumaChromaConverter.ToBlueGreenRedAlpha(frame, matrix, blueGreenRedAlpha);
            return;
        }

        Resample(frame, Prepare(frame));
        LumaChromaConverter.ToBlueGreenRedAlpha(new LumaChromaPlanes(_luma, _blue, _red, Width, Height, _horizontalShift, _verticalShift), matrix, blueGreenRedAlpha);
    }

    /// <summary>Resizes the native planes into the reusable preview buffers.</summary>
    /// <param name="frame">The source picture.</param>
    /// <param name="resamplers">The resamplers made for the source size.</param>
    private void Resample(VideoFrame frame, PlaneResamplers resamplers)
    {
        if (frame.BitsPerSample <= VideoFrame.ByteSampleBits)
        {
            resamplers.Luma.Resample(frame.Y, _luma);
            resamplers.Colour.Resample(frame.U, _blue);
            resamplers.Colour.Resample(frame.V, _red);
            return;
        }

        var shift = frame.BitsPerSample - VideoFrame.ByteSampleBits;
        resamplers.Luma.ResampleWide(frame.Y16, _luma, shift);
        resamplers.Colour.ResampleWide(frame.U16, _blue, shift);
        resamplers.Colour.ResampleWide(frame.V16, _red, shift);
    }

    /// <summary>Makes the resamplers for a source size, unless they exist already.</summary>
    /// <param name="frame">The source picture with its luma and chroma layout.</param>
    /// <returns>The resamplers for the picture's size.</returns>
    private PlaneResamplers Prepare(VideoFrame frame)
    {
        if (_resamplers is { } current && frame.Width == _sourceWidth && frame.Height == _sourceHeight
            && frame.HorizontalChromaShift == _horizontalShift && frame.VerticalChromaShift == _verticalShift)
        {
            return current;
        }

        _sourceWidth = frame.Width;
        _sourceHeight = frame.Height;
        _horizontalShift = frame.HorizontalChromaShift;
        _verticalShift = frame.VerticalChromaShift;
        var chromaWidth = ((Width - 1) >> _horizontalShift) + 1;
        var chromaHeight = ((Height - 1) >> _verticalShift) + 1;
        var chromaLength = chromaWidth * chromaHeight;
        if (_blue.Length < chromaLength)
        {
            _blue = new byte[chromaLength];
            _red = new byte[chromaLength];
        }

        var resamplers = new PlaneResamplers(
            new PlaneResampler(_sourceWidth, _sourceHeight, Width, Height),
            new PlaneResampler(frame.ChromaWidth, frame.ChromaHeight, chromaWidth, chromaHeight));
        _resamplers = resamplers;
        return resamplers;
    }

    /// <summary>The luma and colour resamplers for one source size.</summary>
    /// <param name="Luma">Resizes the luma plane.</param>
    /// <param name="Colour">Resizes the colour planes.</param>
    private sealed record PlaneResamplers(PlaneResampler Luma, PlaneResampler Colour);
}
