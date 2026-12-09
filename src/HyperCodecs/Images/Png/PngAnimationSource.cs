// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Png;

/// <summary>Views packed frames without allocating a converted frame sequence.</summary>
/// <param name="fullFrames">The complete canvases, if supplied.</param>
/// <param name="rectangles">The positioned rectangles, if supplied.</param>
/// <param name="defaultImage">The still-only image, when supplied.</param>
/// <param name="separateDefault">Whether IDAT is outside the animation.</param>
internal readonly ref struct PngAnimationSource(
    ReadOnlySpan<ImageAnimationFrame> fullFrames,
    ReadOnlySpan<PngAnimationRectangle> rectangles,
    ReadOnlySpan<byte> defaultImage,
    bool separateDefault)
{
    /// <summary>The public argument containing the animation frames.</summary>
    private const string FramesParameter = "frames";

    /// <summary>Complete canvases, read without copying.</summary>
    private readonly ReadOnlySpan<ImageAnimationFrame> _fullFrames = fullFrames;

    /// <summary>Positioned frame rectangles, read without copying.</summary>
    private readonly ReadOnlySpan<PngAnimationRectangle> _rectangles = rectangles;

    /// <summary>Gets the animation frame count without the optional default image.</summary>
    internal int Count => _fullFrames.Length + _rectangles.Length;

    /// <summary>Gets the pixels visible to a still decoder instead of the animation.</summary>
    internal ReadOnlySpan<byte> DefaultImage { get; } = defaultImage;

    /// <summary>Gets whether IDAT is outside the animation.</summary>
    internal bool SeparateDefault { get; } = separateDefault;

    /// <summary>Gets the selected frame and its canvas operations.</summary>
    /// <param name="index">The zero-based animation frame.</param>
    /// <param name="canvas">The dimensions used for complete canvases.</param>
    /// <returns>The frame rectangle, which may cover the entire canvas.</returns>
    internal PngAnimationRectangle GetFrame(int index, ImageSize canvas)
    {
        if (_fullFrames.IsEmpty)
        {
            return _rectangles[index];
        }

        ref readonly var frame = ref _fullFrames[index];
        return new(frame.Pixels, canvas, 0, 0, frame.Delay, PngFrameBlend.Source, PngFrameDisposal.Keep);
    }

    /// <summary>Checks dimensions, delays, buffers, and frame operations before any output is written.</summary>
    /// <param name="size">The canvas dimensions.</param>
    /// <param name="cancellationToken">Cancels frame validation.</param>
    internal void Validate(ImageSize size, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(Count, FramesParameter);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Width, nameof(size));
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(size.Height, nameof(size));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size.Width, int.MaxValue / ImageSize.PixelBytes / size.Height, nameof(size));
        if (SeparateDefault)
        {
            ArgumentOutOfRangeException.ThrowIfNotEqual(DefaultImage.Length, size.RedGreenBlueAlphaByteCount, nameof(defaultImage));
        }

        if (!SeparateDefault && _fullFrames.IsEmpty)
        {
            // An animated IDAT is also the default image and must match IHDR.
            ArgumentOutOfRangeException.ThrowIfNotEqual(_rectangles[0].Size, size, FramesParameter);
        }

        for (var index = 0; index < Count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var frame = GetFrame(index, size);
            ValidateFrame(frame, size);
        }
    }

    /// <summary>Checks the frame bounds, controls and pixel buffer.</summary>
    /// <param name="frame">The frame to validate.</param>
    /// <param name="canvas">The validated canvas dimensions.</param>
    private void ValidateFrame(in PngAnimationRectangle frame, ImageSize canvas)
    {
        if (_fullFrames.IsEmpty)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frame.Size.Width, FramesParameter);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(frame.Size.Height, FramesParameter);
            ArgumentOutOfRangeException.ThrowIfNegative(frame.X, FramesParameter);
            ArgumentOutOfRangeException.ThrowIfNegative(frame.Y, FramesParameter);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Size.Width, canvas.Width - frame.X, FramesParameter);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Size.Height, canvas.Height - frame.Y, FramesParameter);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)frame.Blend, (uint)PngFrameBlend.Over, FramesParameter);
            ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)frame.Disposal, (uint)PngFrameDisposal.Previous, FramesParameter);
        }

        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Pixels.Length, frame.Size.RedGreenBlueAlphaByteCount, FramesParameter);
        ArgumentOutOfRangeException.ThrowIfNegative(frame.Delay.Ticks, FramesParameter);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frame.Delay.Ticks, PngFrameDelay.MaximumTicks, FramesParameter);
    }
}
