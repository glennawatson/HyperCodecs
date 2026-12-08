// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.OpenExr;

/// <summary>A caller-owned OpenEXR output buffer for either floating-point or RGBA8 pixels.</summary>
/// <param name="floatingPoint">The HDR destination, or an empty span for RGBA8 output.</param>
/// <param name="redGreenBlueAlpha">The RGBA8 destination, or an empty span for HDR output.</param>
internal readonly ref struct OpenExrOutput(Span<float> floatingPoint, Span<byte> redGreenBlueAlpha)
{
    /// <summary>The green component index.</summary>
    private const int GreenIndex = 1;

    /// <summary>The blue component index.</summary>
    private const int BlueIndex = 2;

    /// <summary>The alpha component index.</summary>
    private const int AlphaIndex = 3;

    /// <summary>The output span for HDR samples.</summary>
    private readonly Span<float> _floatPixels = floatingPoint;

    /// <summary>The output span for RGBA8 samples.</summary>
    private readonly Span<byte> _redGreenBlueAlphaPixels = redGreenBlueAlpha;

    /// <summary>Gets the number of interleaved channel samples the output buffer can hold.</summary>
    internal int Capacity => _floatPixels.IsEmpty ? _redGreenBlueAlphaPixels.Length : _floatPixels.Length;

    /// <summary>Writes the scanlines covered by a decoded chunk into their final positions.</summary>
    /// <param name="raw">The validated planar pixel bytes for the chunk.</param>
    /// <param name="channels">The output channel layout.</param>
    /// <param name="imageWidth">The full output width.</param>
    /// <param name="region">The output rectangle covered by the chunk.</param>
    /// <param name="cancellationToken">Cancels pixel conversion between scanlines.</param>
    internal void WriteChunk(
        ReadOnlySpan<byte> raw,
        in OpenExrChannels channels,
        int imageWidth,
        OpenExrRegion region,
        CancellationToken cancellationToken)
    {
        var rowBytes = region.Width * channels.BytesPerPixel;
        for (var y = 0; y < region.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var output = (((region.Y + y) * imageWidth) + region.X) * ImageSize.PixelBytes;
            WriteRow(raw[..rowBytes], output, region.Width, channels);
            raw = raw[rowBytes..];
        }
    }

    /// <summary>Writes linear, straight-alpha bytes, with no transfer curve or tone mapping.</summary>
    /// <param name="pixel">The destination starting at the pixel.</param>
    /// <param name="red">The stored red sample.</param>
    /// <param name="green">The stored green sample.</param>
    /// <param name="blue">The stored blue sample.</param>
    /// <param name="alpha">The stored alpha sample.</param>
    private static void WriteRedGreenBlueAlpha8(Span<byte> pixel, float red, float green, float blue, float alpha)
    {
        // Zero-alpha EXR pixels may carry emitted light, so leave their RGB values intact.
        var divisor = alpha > 0 && float.IsFinite(alpha) ? alpha : 1;
        pixel[0] = Quantize(red / divisor);
        pixel[GreenIndex] = Quantize(green / divisor);
        pixel[BlueIndex] = Quantize(blue / divisor);
        pixel[AlphaIndex] = Quantize(alpha);
    }

    /// <summary>Clamps linear samples to byte range, treating NaN as zero.</summary>
    /// <param name="value">The linear sample.</param>
    /// <returns>The nearest byte sample.</returns>
    private static byte Quantize(float value) =>
        value > 0 ? (byte)MathF.Round(Math.Min(value, 1) * byte.MaxValue) : (byte)0;

    /// <summary>Interleaves the output channels of one planar scanline.</summary>
    /// <param name="row">The complete stored scanline.</param>
    /// <param name="output">The first destination sample index.</param>
    /// <param name="width">The number of pixels in the scanline.</param>
    /// <param name="channels">The output channel layout.</param>
    private void WriteRow(ReadOnlySpan<byte> row, int output, int width, in OpenExrChannels channels)
    {
        for (var x = 0; x < width; x++)
        {
            var red = channels.Red.Read(row, width, x, 0);
            var green = channels.Green.Read(row, width, x, 0);
            var blue = channels.Blue.Read(row, width, x, 0);
            var alpha = channels.Alpha.Read(row, width, x, 1);
            if (!_floatPixels.IsEmpty)
            {
                _floatPixels[output] = red;
                _floatPixels[output + GreenIndex] = green;
                _floatPixels[output + BlueIndex] = blue;
                _floatPixels[output + AlphaIndex] = alpha;
            }
            else
            {
                WriteRedGreenBlueAlpha8(_redGreenBlueAlphaPixels[output..], red, green, blue, alpha);
            }

            output += ImageSize.PixelBytes;
        }
    }
}
