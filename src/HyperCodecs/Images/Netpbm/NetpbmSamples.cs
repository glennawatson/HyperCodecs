// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Netpbm;

/// <summary>Converts stored brightness and colour samples to straight RGBA8.</summary>
internal static class NetpbmSamples
{
    /// <summary>The blue channel index in RGB and RGBA.</summary>
    private const int BlueChannel = NetpbmLayout.RedGreenBlueDepth - 1;

    /// <summary>The alpha channel index in RGBA.</summary>
    private const int AlphaChannel = NetpbmLayout.RedGreenBlueDepth;

    /// <summary>The divisor for rounding a normalized sample to its nearest byte.</summary>
    private const int Half = 2;

    /// <summary>Decodes a plain PGM or PPM raster without converting the input to a string.</summary>
    /// <param name="source">The ASCII raster.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="layout">The raster dimensions and sample range.</param>
    /// <param name="cancellationToken">Cancels token scanning.</param>
    internal static void DecodePlain(ReadOnlySpan<byte> source, Span<byte> destination, NetpbmLayout layout, CancellationToken cancellationToken)
    {
        for (var offset = 0; offset < destination.Length; offset += ImageSize.PixelBytes)
        {
            var red = ReadPlainSample(ref source, layout.Maximum, cancellationToken);
            var green = layout.Tuple == NetpbmTuple.RedGreenBlue ? ReadPlainSample(ref source, layout.Maximum, cancellationToken) : red;
            var blue = layout.Tuple == NetpbmTuple.RedGreenBlue ? ReadPlainSample(ref source, layout.Maximum, cancellationToken) : red;
            WritePixel(destination[offset..], red, green, blue, byte.MaxValue);
        }
    }

    /// <summary>Decodes the first raw PGM, PPM or PAM raster.</summary>
    /// <param name="source">The raw raster and any following images.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="layout">The declared raw sample layout.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <exception cref="NotSupportedException">The PAM tuple has no supported visual interpretation.</exception>
    /// <exception cref="InvalidDataException">The sample raster is truncated.</exception>
    internal static void DecodeRaw(ReadOnlySpan<byte> source, Span<byte> destination, NetpbmLayout layout, CancellationToken cancellationToken)
    {
        if (layout.Tuple == NetpbmTuple.Unknown)
        {
            throw new NotSupportedException("The PAM tuple type has no supported visual interpretation.");
        }

        var sampleBytes = layout.Maximum <= byte.MaxValue ? sizeof(byte) : sizeof(ushort);
        var pixelCount = destination.Length / ImageSize.PixelBytes;
        if (source.Length / sampleBytes / layout.Depth < pixelCount)
        {
            throw new InvalidDataException("The Netpbm sample raster is truncated.");
        }

        if (layout.Maximum == byte.MaxValue && NetpbmByteRaster.TryDecode(source, destination, layout, cancellationToken))
        {
            return;
        }

        var colorChannels = layout.Tuple is NetpbmTuple.RedGreenBlue or NetpbmTuple.RedGreenBlueAlpha ? NetpbmLayout.RedGreenBlueDepth : NetpbmLayout.GrayDepth;
        var hasAlpha = layout.Tuple is NetpbmTuple.RedGreenBlueAlpha or NetpbmTuple.GrayAlpha or NetpbmTuple.BlackAndWhiteAlpha;
        var samples = new RawLayout(layout.Depth * sampleBytes, sampleBytes, layout.Maximum, colorChannels, hasAlpha);
        DecodeRawRows(source, destination, layout.Size, samples, cancellationToken);
    }

    /// <summary>Writes one pixel, preserving RGB values even when the alpha sample is zero.</summary>
    /// <param name="destination">The output starting at the pixel.</param>
    /// <param name="red">The red or brightness value.</param>
    /// <param name="green">The green or brightness value.</param>
    /// <param name="blue">The blue or brightness value.</param>
    /// <param name="alpha">The unassociated opacity value.</param>
    internal static void WritePixel(Span<byte> destination, byte red, byte green, byte blue, byte alpha)
    {
        destination[0] = red;
        destination[1] = green;
        destination[BlueChannel] = blue;
        destination[AlphaChannel] = alpha;
    }

    /// <summary>Reads and scales each stored row independently.</summary>
    /// <param name="source">The raw raster.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="samples">The raw pixel layout.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void DecodeRawRows(ReadOnlySpan<byte> source, Span<byte> destination, ImageSize size, RawLayout samples, CancellationToken cancellationToken)
    {
        var stride = size.Width * ImageSize.PixelBytes;
        while (!destination.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var offset = 0; offset < stride; offset += ImageSize.PixelBytes)
            {
                DecodeRawPixel(source, destination[offset..], samples);
                source = source[samples.PixelBytes..];
            }

            destination = destination[stride..];
        }
    }

    /// <summary>Converts a stored pixel, ignoring any additional undeclared colour planes.</summary>
    /// <param name="source">The input starting at the pixel.</param>
    /// <param name="destination">The output starting at the pixel.</param>
    /// <param name="layout">The stored sample layout.</param>
    private static void DecodeRawPixel(ReadOnlySpan<byte> source, Span<byte> destination, RawLayout layout)
    {
        var red = ReadRawSample(source, 0, layout);
        var green = layout.ColorChannels == NetpbmLayout.RedGreenBlueDepth ? ReadRawSample(source, 1, layout) : red;
        var blue = layout.ColorChannels == NetpbmLayout.RedGreenBlueDepth ? ReadRawSample(source, BlueChannel, layout) : red;
        var alpha = layout.HasAlpha ? ReadRawSample(source, layout.ColorChannels, layout) : byte.MaxValue;
        WritePixel(destination, red, green, blue, alpha);
    }

    /// <summary>Reads a big-endian one- or two-byte sample and scales it to a byte.</summary>
    /// <param name="source">The input starting at the pixel.</param>
    /// <param name="channel">The zero-based channel index.</param>
    /// <param name="layout">The stored sample layout.</param>
    /// <returns>The scaled sample.</returns>
    /// <exception cref="InvalidDataException">The sample exceeds the declared maximum.</exception>
    private static byte ReadRawSample(ReadOnlySpan<byte> source, int channel, RawLayout layout)
    {
        var sample = layout.SampleBytes == sizeof(byte) ? source[channel] : BinaryPrimitives.ReadUInt16BigEndian(source[(channel * sizeof(ushort))..]);
        if (sample > layout.Maximum)
        {
            throw new InvalidDataException("A Netpbm sample exceeds the declared maximum.");
        }

        return Scale(sample, layout.Maximum);
    }

    /// <summary>Reads a decimal sample and scales it to a byte.</summary>
    /// <param name="source">The remaining plain raster.</param>
    /// <param name="maximum">The declared maximum sample.</param>
    /// <param name="cancellationToken">Cancels token scanning.</param>
    /// <returns>The scaled sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte ReadPlainSample(ref ReadOnlySpan<byte> source, int maximum, CancellationToken cancellationToken) =>
        Scale(NetpbmTokens.ReadNumber(ref source, maximum, cancellationToken), maximum);

    /// <summary>Maps the legal sample range to 0 through 255, rounding to the nearest byte.</summary>
    /// <param name="value">The stored sample.</param>
    /// <param name="maximum">The declared sample maximum.</param>
    /// <returns>The scaled sample.</returns>
    private static byte Scale(int value, int maximum) =>
        maximum == byte.MaxValue ? (byte)value : (byte)(((value * byte.MaxValue) + (maximum / Half)) / maximum);

    /// <summary>Describes the planes needed to convert a raw pixel.</summary>
    /// <param name="PixelBytes">The stored pixel stride, including unused planes.</param>
    /// <param name="SampleBytes">The stored sample width.</param>
    /// <param name="Maximum">The maximum stored sample.</param>
    /// <param name="ColorChannels">The number of colour channels, not including any alpha channel.</param>
    /// <param name="HasAlpha">Whether an opacity sample follows the colour samples.</param>
    private readonly record struct RawLayout(int PixelBytes, int SampleBytes, int Maximum, int ColorChannels, bool HasAlpha);
}
