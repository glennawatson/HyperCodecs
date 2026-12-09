// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images;
using HyperCodecs.Images.JpegXr;

namespace HyperCodecs.Tests;

/// <summary>Encodes small JPEG XR images and splits them into the parts the tests rebuild.</summary>
internal static class JpegXrTestImages
{
    /// <summary>The bytes of the signature, the version byte, the flags, the format byte and the short dimensions.</summary>
    internal const int ShortHeaderBytes = 16;

    /// <summary>The bytes of the plane header, empty profile and tile start code that follow the dimensions.</summary>
    internal const int TileHeaderBytes = 10;

    /// <summary>The bytes of the signature and the version byte.</summary>
    internal const int SignatureBytes = 9;

    /// <summary>The offset of the high flags byte, counted from the signature.</summary>
    internal const int FlagsOffset = 9;

    /// <summary>The number of bits that the orientation field is shifted within the high flags byte.</summary>
    internal const int OrientationShift = 3;

    /// <summary>The first plane header byte of an unscaled 4:4:4 plane.</summary>
    private const byte UnscaledPlane = 0x63;

    /// <summary>The first plane header byte of a scaled 4:4:4 plane.</summary>
    private const byte ScaledPlane = 0x73;

    /// <summary>The room for one macroblock's entropy bits.</summary>
    private const int PayloadCapacity = 64;

    /// <summary>The red byte of a pixel.</summary>
    private const int RedOffset = 0;

    /// <summary>The green byte of a pixel.</summary>
    private const int GreenOffset = 1;

    /// <summary>The blue byte of a pixel.</summary>
    private const int BlueOffset = 2;

    /// <summary>The number of bytes of one color.</summary>
    private const int ChannelCount = 3;

    /// <summary>The alpha byte of a pixel.</summary>
    private const int AlphaOffset = 3;

    /// <summary>Gets the raw codestream signature.</summary>
    private static ReadOnlySpan<byte> Signature => "WMPHOTO\0"u8;

    /// <summary>Encodes an image whose macroblock columns each have one colour.</summary>
    /// <param name="size">The image size.</param>
    /// <param name="colours">The packed red, green and blue bytes of each 16-pixel column, repeating.</param>
    /// <returns>The wrapped file.</returns>
    internal static byte[] Encode(ImageSize size, ReadOnlySpan<byte> colours)
    {
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var columns = colours.Length / ChannelCount;
        for (var y = 0; y < size.Height; y++)
        {
            for (var x = 0; x < size.Width; x++)
            {
                var colour = ((x / JpegXrWindow.MacroblockEdge) % columns) * ChannelCount;
                var offset = ((y * size.Width) + x) * ImageSize.PixelBytes;
                pixels[offset + RedOffset] = colours[colour];
                pixels[offset + GreenOffset] = colours[colour + 1];
                pixels[offset + BlueOffset] = colours[colour + BlueOffset];
                pixels[offset + AlphaOffset] = byte.MaxValue;
            }
        }

        var writer = new ArrayBufferWriter<byte>();
        JpegXrEncoder.Encode(pixels, size, writer, CancellationToken.None);
        return writer.WrittenSpan.ToArray();
    }

    /// <summary>Builds the raw codestream of a sixteen-pixel image whose only macroblock has the given residual.</summary>
    /// <param name="residual">The coefficient difference from the all-zero predictor.</param>
    /// <param name="scaled">Whether the plane header selects the scaled transform.</param>
    /// <returns>The raw codestream.</returns>
    internal static byte[] RawWithResidual(JpegXrCoefficients residual, bool scaled)
    {
        var file = Encode(new(JpegXrWindow.MacroblockEdge, JpegXrWindow.MacroblockEdge), [0, 0, 0]);
        var header = file.AsSpan(CodestreamOffset(file), ShortHeaderBytes + TileHeaderBytes).ToArray();
        header[ShortHeaderBytes] = scaled ? ScaledPlane : UnscaledPlane;
        var payload = new byte[PayloadCapacity];
        var output = new JpegXrEntropyOutput(payload);
        var luma = JpegXrAverageEntropy.CreateModel();
        var chroma = JpegXrAverageEntropy.CreateModel();
        JpegXrAverageEntropyEncoder.Write(ref output, residual, ref luma, ref chroma);
        var length = output.Finish();
        return [.. header, .. payload.AsSpan(0, length)];
    }

    /// <summary>Finds the start of the raw codestream within a wrapped file.</summary>
    /// <param name="file">The wrapped file.</param>
    /// <returns>The offset of the signature.</returns>
    internal static int CodestreamOffset(byte[] file) => file.AsSpan().IndexOf(Signature);

    /// <summary>Decodes a wrapped file or raw codestream.</summary>
    /// <param name="source">The bytes to decode.</param>
    /// <param name="size">The expected output size.</param>
    /// <returns>The packed pixels.</returns>
    internal static byte[] Decode(ReadOnlyMemory<byte> source, ImageSize size)
    {
        var output = new byte[size.RedGreenBlueAlphaByteCount];
        _ = ImageDecoders.Decode(source, output, CancellationToken.None);
        return output;
    }
}
