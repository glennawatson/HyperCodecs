// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.JpegXl;

/// <summary>Reconstructs and packs the supported eight-bit Modular sample planes.</summary>
internal static class JpegXlPixels
{
    /// <summary>The number of RGB colour channels.</summary>
    internal const int RedGreenBlueChannels = 3;

    /// <summary>The blue channel index in packed RGBA8.</summary>
    private const int Blue = 2;

    /// <summary>The bit shift for the green channel in a packed little-endian pixel.</summary>
    private const int GreenShift = 8;

    /// <summary>The bit shift for the blue channel in a packed little-endian pixel.</summary>
    private const int BlueShift = 16;

    /// <summary>The bit shift for the alpha channel in a packed little-endian pixel.</summary>
    private const int AlphaShift = 24;

    /// <summary>Reconstructs one sample plane using ISO/IEC 18181-1:2024 Annex H.</summary>
    /// <param name="bits">The group entropy reader.</param>
    /// <param name="entropy">The residual decoder.</param>
    /// <param name="tree">The prediction tree for this group.</param>
    /// <param name="layout">The dimensions and order of the plane.</param>
    /// <param name="workspace">The channel storage followed by the weighted predictor's scratch space.</param>
    /// <param name="cancellationToken">Cancels pixel decoding.</param>
    /// <exception cref="InvalidDataException">A reconstructed sample exceeds its permitted range.</exception>
    internal static void ReadPlane(
        ref JpegXlBits bits,
        JpegXlEntropy entropy,
        scoped ReadOnlySpan<JpegXlDecision> tree,
        scoped JpegXlPlaneLayout layout,
        scoped Span<int> workspace,
        CancellationToken cancellationToken)
    {
        const int MaximumCodedMagnitude = 1 << 18;
        var channel = layout.Channels[layout.Channel];
        var size = channel.Size;
        var previousChannels = layout.Channels[..layout.Channel];
        var plane = workspace.Slice(channel.Offset, channel.Length);
        Span<int> guesses = stackalloc int[JpegXlWeightedPredictor.Predictors];
        var weighted = new JpegXlWeightedPredictor(workspace[layout.SampleCount..], guesses, layout.WeightParameters, size.Width);
        for (var y = 0; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = y * size.Width;
            var previousGradient = 0;
            for (var x = 0; x < size.Width; x++)
            {
                var index = row + x;
                var neighbours = JpegXlNeighbours.Read(plane, x, y, size.Width);
                var (weightedPrediction, error) = weighted.Predict(neighbours, x, y);
                var current = new JpegXlSample(size, layout.Channel, x, y, neighbours, previousGradient, error, channel.Meta);
                var prediction = JpegXlPredictionTree.Resolve(tree, in current, previousChannels, workspace);
                var guess = neighbours.Predict(prediction.Predictor, weightedPrediction);
                var residual = JpegXlHybridInteger.Signed(entropy.ReadValue(ref bits, prediction.Context));
                var sample = guess + (long)prediction.Offset + ((long)residual * prediction.Multiplier);
                if (sample is < -MaximumCodedMagnitude or > MaximumCodedMagnitude)
                {
                    throw new InvalidDataException("JPEG XL Modular sample exceeds the supported reconstruction range.");
                }

                plane[index] = (int)sample;
                weighted.Update((int)sample, x, y);
                previousGradient = neighbours.Gradient;
            }
        }
    }

    /// <summary>Packs the colour and alpha planes as straight RGBA8.</summary>
    /// <param name="samples">The reconstructed sample storage.</param>
    /// <param name="channels">The sample planes ordered by output channel.</param>
    /// <param name="output">The packed output region.</param>
    /// <param name="metadata">The geometry and channel layout.</param>
    /// <param name="cancellationToken">Cancels pixel packing.</param>
    internal static void Pack(ReadOnlySpan<int> samples, ReadOnlySpan<JpegXlChannel> channels, Span<byte> output, JpegXlMetadata metadata, CancellationToken cancellationToken)
    {
        var length = metadata.Size.Width * metadata.Size.Height;
        var colours = metadata.Gray ? 1 : RedGreenBlueChannels;
        var red = samples.Slice(channels[0].Offset, length);
        var green = metadata.Gray ? red : samples.Slice(channels[1].Offset, length);
        var blue = metadata.Gray ? red : samples.Slice(channels[Blue].Offset, length);
        var alpha = metadata.Alpha ? samples.Slice(channels[colours].Offset, length) : default;
        for (var y = 0; y < metadata.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var width = metadata.Size.Width;
            var start = y * width;
            var row = output.Slice(start * ImageSize.PixelBytes, width * ImageSize.PixelBytes);
            var rowAlpha = alpha.IsEmpty ? alpha : alpha.Slice(start, width);
            PackRow(red.Slice(start, width), green.Slice(start, width), blue.Slice(start, width), rowAlpha, row);
        }
    }

    /// <summary>Packs one row with a portable SIMD path and scalar remainder.</summary>
    /// <param name="red">The red or luma samples.</param>
    /// <param name="green">The green or orange chroma samples.</param>
    /// <param name="blue">The blue or green chroma samples.</param>
    /// <param name="alpha">The alpha samples, or empty for an opaque row.</param>
    /// <param name="output">The packed row.</param>
    private static void PackRow(ReadOnlySpan<int> red, ReadOnlySpan<int> green, ReadOnlySpan<int> blue, ReadOnlySpan<int> alpha, Span<byte> output)
    {
        var index = Vector.IsHardwareAccelerated
            ? PackVectors(red, green, blue, alpha, MemoryMarshal.Cast<byte, int>(output))
            : 0;
        for (; index < red.Length; index++)
        {
            var alphaValue = alpha.IsEmpty ? byte.MaxValue : alpha[index];
            Write(output.Slice(index * ImageSize.PixelBytes, ImageSize.PixelBytes), red[index], green[index], blue[index], alphaValue);
        }
    }

    /// <summary>Packs complete vectors of reconstructed samples.</summary>
    /// <param name="red">The red or luma samples.</param>
    /// <param name="green">The green or orange chroma samples.</param>
    /// <param name="blue">The blue or green chroma samples.</param>
    /// <param name="alpha">The alpha samples, or empty for an opaque row.</param>
    /// <param name="output">The little-endian packed pixels.</param>
    /// <returns>The number of pixels packed.</returns>
    /// <exception cref="InvalidDataException">A sample is outside the eight-bit channel range.</exception>
    private static int PackVectors(
        ReadOnlySpan<int> red,
        ReadOnlySpan<int> green,
        ReadOnlySpan<int> blue,
        ReadOnlySpan<int> alpha,
        Span<int> output)
    {
        var width = Vector<int>.Count;
        var maximum = new Vector<uint>(byte.MaxValue);
        var opaque = new Vector<int>(byte.MaxValue);
        var index = 0;
        for (; index <= red.Length - width; index += width)
        {
            Vector<int> redLanes = new(red[index..]);
            Vector<int> greenLanes = new(green[index..]);
            Vector<int> blueLanes = new(blue[index..]);
            var alphaValue = alpha.IsEmpty ? opaque : new Vector<int>(alpha[index..]);
            if (Vector.GreaterThanAny(Vector.AsVectorUInt32(redLanes | greenLanes | blueLanes | alphaValue), maximum))
            {
                throw new InvalidDataException("Invalid JPEG XL reconstructed RGBA sample.");
            }

            (redLanes | (greenLanes << GreenShift) | (blueLanes << BlueShift) | (alphaValue << AlphaShift)).CopyTo(output[index..]);
        }

        return index;
    }

    /// <summary>Stores a pixel after checking its colour and alpha ranges.</summary>
    /// <param name="pixel">The destination pixel.</param>
    /// <param name="red">The red sample.</param>
    /// <param name="green">The green sample.</param>
    /// <param name="blue">The blue sample.</param>
    /// <param name="alpha">The straight alpha sample.</param>
    /// <exception cref="InvalidDataException">A sample is outside the eight-bit channel range.</exception>
    private static void Write(Span<byte> pixel, int red, int green, int blue, int alpha)
    {
        if ((uint)(red | green | blue | alpha) > byte.MaxValue)
        {
            throw new InvalidDataException("Invalid JPEG XL reconstructed RGBA sample.");
        }

        pixel[0] = (byte)red;
        pixel[1] = (byte)green;
        pixel[Blue] = (byte)blue;
        pixel[^1] = (byte)alpha;
    }
}
