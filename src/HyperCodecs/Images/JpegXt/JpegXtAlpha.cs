// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images.Jpeg;

namespace HyperCodecs.Images.JpegXt;

/// <summary>Decodes and applies JPEG XT Part 9 base alpha.</summary>
internal static class JpegXtAlpha
{
    /// <summary>Applies the coded opacity to an RGBA8 image.</summary>
    /// <param name="extensions">The validated JPEG XT extensions.</param>
    /// <param name="destination">The packed output containing the base colour pixels.</param>
    /// <param name="size">The base image dimensions.</param>
    /// <param name="cancellationToken">Cancels alpha decoding or pixel conversion.</param>
    internal static void Apply(JpegXtExtensions extensions, Span<byte> destination, ImageSize size, CancellationToken cancellationToken)
    {
        var source = extensions.GetSingle(JpegXtBoxType.Alpha, cancellationToken);
        var specification = extensions.GetSingle(JpegXtBoxType.AlphaSpecification, cancellationToken);
        if (source.IsEmpty && specification.IsEmpty && !extensions.HasBaseAlpha
            && !extensions.Contains(JpegXtBoxType.Alpha) && !extensions.Contains(JpegXtBoxType.AlphaSpecification))
        {
            return;
        }

        ValidateAlphaJpeg(source, size, cancellationToken);
        var composition = ReadComposition(specification.Span, cancellationToken);
        if (composition.Mode == JpegXtAlphaMode.Opaque)
        {
            return;
        }

        var alphaBuffer = ArrayPool<byte>.Shared.Rent(size.RedGreenBlueAlphaByteCount);
        try
        {
            var alpha = alphaBuffer.AsSpan(0, size.RedGreenBlueAlphaByteCount);
            _ = JpegImage.Decode(source, alpha, cancellationToken);
            Merge(alpha, destination, size, composition, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(alphaBuffer);
        }
    }

    /// <summary>Reads the base alpha merging settings without dropping non-default transforms.</summary>
    /// <param name="source">The ASPC box content.</param>
    /// <param name="cancellationToken">Cancels subbox parsing.</param>
    /// <returns>The alpha composition method and optional matte.</returns>
    /// <exception cref="NotSupportedException">The alpha specification requires an unsupported transform.</exception>
    internal static JpegXtAlphaComposition ReadComposition(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var composition = new JpegXtAlphaComposition(JpegXtAlphaMode.Straight, 0, 0, 0);
        var hasComposition = false;
        var curve = ReadOnlySpan<byte>.Empty;
        var output = ReadOnlySpan<byte>.Empty;
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var content = JpegXtSubBoxes.Read(ref source, out var type);
            switch (type)
            {
                case JpegXtBoxType.AlphaComposition when !hasComposition:
                {
                    composition = JpegXtAlphaComposition.Read(content);
                    hasComposition = true;
                    break;
                }

                case JpegXtBoxType.Curve when curve.IsEmpty && !content.IsEmpty:
                {
                    curve = content;
                    break;
                }

                case JpegXtBoxType.OutputConversion when output.IsEmpty && !content.IsEmpty:
                {
                    output = content;
                    break;
                }

                case JpegXtBoxType.BaseDiscreteCosineTransform or JpegXtBoxType.RefinementSpecification when content is [0]:
                {
                    break;
                }

                default:
                {
                    throw new NotSupportedException("The JPEG XT alpha transformation is not supported.");
                }
            }
        }

        ValidateOutput(output, curve);
        return composition;
    }

    /// <summary>Checks that the optional output conversion is the standard byte to unit-range mapping.</summary>
    /// <param name="output">The OCON box content.</param>
    /// <param name="curve">The CURV box content.</param>
    /// <exception cref="NotSupportedException">The output conversion is not the default byte alpha mapping.</exception>
    private static void ValidateOutput(ReadOnlySpan<byte> output, ReadOnlySpan<byte> curve)
    {
        const int OutputBytes = 3;
        const int Nibble = 4;
        const byte Clamp = 0x02;
        const byte Lookup = 0x01;
        const byte ClampAndLookup = Clamp | Lookup;
        if (output.IsEmpty || output is [0 or Clamp, 0, 0])
        {
            return;
        }

        if (output.Length != OutputBytes || output[0] is not (Lookup or ClampAndLookup) || !IsByteAlphaCurve(curve, output[1] >> Nibble))
        {
            throw new NotSupportedException("Only the default JPEG XT byte alpha output conversion is supported.");
        }
    }

    /// <summary>Tests whether the curve maps the byte alpha domain to the unit interval.</summary>
    /// <param name="curve">The CURV box content.</param>
    /// <param name="index">The table index used for the alpha component.</param>
    /// <returns>Whether the curve is the standard unit-range mapping.</returns>
    private static bool IsByteAlphaCurve(ReadOnlySpan<byte> curve, int index)
    {
        const int ParameterOffset = sizeof(ushort);
        const int CurveBytes = ParameterOffset + (sizeof(float) * 4);
        const int IndexShift = 4;
        const byte CurveMask = 0x0F;
        const byte LinearCurve = 5;
        const byte EndpointRounding = 0x10;
        return curve.Length == CurveBytes && (curve[0] & CurveMask) == LinearCurve && (curve[0] >> IndexShift) == index
            && curve[1] == EndpointRounding && (BinaryPrimitives.ReadInt32BigEndian(curve[ParameterOffset..]) & int.MaxValue) == 0
            && BinaryPrimitives.ReadInt32BigEndian(curve[(ParameterOffset + sizeof(float))..]) == BitConverter.SingleToInt32Bits(1F / byte.MaxValue);
    }

    /// <summary>Checks that the alpha codestream has matching geometry and an eight-bit grayscale frame.</summary>
    /// <param name="source">The ALFA content.</param>
    /// <param name="size">The base image dimensions.</param>
    /// <param name="cancellationToken">Cancels JPEG header parsing.</param>
    /// <exception cref="InvalidDataException">The alpha codestream is invalid or its dimensions do not match.</exception>
    /// <exception cref="NotSupportedException">The alpha codestream is not a basic eight-bit JPEG.</exception>
    private static void ValidateAlphaJpeg(ReadOnlyMemory<byte> source, ImageSize size, CancellationToken cancellationToken)
    {
        const int BytePrecision = 8;
        if (!JpegHeader.Matches(source.Span))
        {
            throw new InvalidDataException("The JPEG XT alpha codestream is missing or invalid.");
        }

        var header = JpegHeader.Read(source.Span, sizeOnly: false, cancellationToken);
        if (header.Components != 1 || header.Size != size)
        {
            throw new InvalidDataException("The JPEG XT alpha codestream must be grayscale and match the base image dimensions.");
        }

        if (header.Precision != BytePrecision || JpegXtMarkers.Read(source, cancellationToken) is not null)
        {
            throw new NotSupportedException("Only basic eight-bit JPEG XT alpha codestreams are supported.");
        }
    }

    /// <summary>Applies opacity and reconstructs straight colours from the specified foreground encoding.</summary>
    /// <param name="opacity">The decoded grayscale JPEG in packed RGBA.</param>
    /// <param name="destination">The packed RGBA output.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="composition">The alpha composition parameters.</param>
    /// <param name="cancellationToken">Cancels conversion between rows.</param>
    /// <exception cref="InvalidDataException">A matte component exceeds the base image precision.</exception>
    private static void Merge(ReadOnlySpan<byte> opacity, Span<byte> destination, ImageSize size, JpegXtAlphaComposition composition, CancellationToken cancellationToken)
    {
        if (composition.Mode == JpegXtAlphaMode.MatteRemoval && (composition.Red > byte.MaxValue || composition.Green > byte.MaxValue || composition.Blue > byte.MaxValue))
        {
            throw new InvalidDataException("JPEG XT matte components exceed the base image precision.");
        }

        var rowBytes = size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < destination.Length; row += rowBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var alphaRow = opacity.Slice(row, rowBytes);
            var targetRow = destination.Slice(row, rowBytes);
            if (composition.Mode == JpegXtAlphaMode.Straight)
            {
                MergeStraightRow(alphaRow, targetRow);
            }
            else
            {
                MergePremultipliedRow(alphaRow, targetRow, composition);
            }
        }
    }

    /// <summary>Copies grayscale samples into the alpha lane without changing the colour lanes.</summary>
    /// <param name="opacity">The grayscale opacity row.</param>
    /// <param name="destination">The packed colour row.</param>
    private static void MergeStraightRow(ReadOnlySpan<byte> opacity, Span<byte> destination)
    {
        var position = Vector128.IsHardwareAccelerated
            ? MergeStraightVector(opacity, destination)
            : 0;
        for (; position < destination.Length; position += ImageSize.PixelBytes)
        {
            destination[position + JpegXtRedGreenBlueAlpha.Alpha] = opacity[position];
        }
    }

    /// <summary>Copies the alpha lane of full vectors and returns the first unprocessed byte offset.</summary>
    /// <param name="opacity">The grayscale opacity row.</param>
    /// <param name="destination">The packed colour row.</param>
    /// <returns>The beginning of the scalar tail.</returns>
    private static int MergeStraightVector(ReadOnlySpan<byte> opacity, Span<byte> destination)
    {
        const uint ColorMask = 0x00FFFFFF;
        const int BitsPerByte = 8;
        const int AlphaShift = JpegXtRedGreenBlueAlpha.Alpha * BitsPerByte;
        var source = MemoryMarshal.Cast<byte, uint>(opacity);
        var target = MemoryMarshal.Cast<byte, uint>(destination);
        ref var from = ref MemoryMarshal.GetReference(source);
        ref var to = ref MemoryMarshal.GetReference(target);
        var colorMask = Vector128.Create(ColorMask);
        var grayMask = Vector128.Create((uint)byte.MaxValue);
        var step = Vector128<uint>.Count;
        var index = 0;
        for (; index <= target.Length - step; index += step)
        {
            var position = (nuint)index;
            var colors = Vector128.LoadUnsafe(ref to, position) & colorMask;
            var alpha = (Vector128.LoadUnsafe(ref from, position) & grayMask) << AlphaShift;
            (colors | alpha).StoreUnsafe(ref to, position);
        }

        return index * ImageSize.PixelBytes;
    }

    /// <summary>Combines a row of premultiplied colours with the decoded opacity.</summary>
    /// <param name="opacity">The grayscale opacity row.</param>
    /// <param name="destination">The packed colour row.</param>
    /// <param name="composition">The composition parameters.</param>
    private static void MergePremultipliedRow(ReadOnlySpan<byte> opacity, Span<byte> destination, JpegXtAlphaComposition composition)
    {
        var matte = composition.Mode == JpegXtAlphaMode.MatteRemoval ? composition : default;
        for (var index = 0; index < destination.Length; index += ImageSize.PixelBytes)
        {
            var alpha = opacity[index];
            destination[index + JpegXtRedGreenBlueAlpha.Alpha] = alpha;
            if (alpha == byte.MaxValue)
            {
                continue;
            }

            destination[index + JpegXtRedGreenBlueAlpha.Red] = Restore(destination[index + JpegXtRedGreenBlueAlpha.Red], alpha, matte.Red);
            destination[index + JpegXtRedGreenBlueAlpha.Green] = Restore(destination[index + JpegXtRedGreenBlueAlpha.Green], alpha, matte.Green);
            destination[index + JpegXtRedGreenBlueAlpha.Blue] = Restore(destination[index + JpegXtRedGreenBlueAlpha.Blue], alpha, matte.Blue);
        }
    }

    /// <summary>Recovers a straight component after removing the optional matte contribution.</summary>
    /// <param name="sample">The decoded premultiplied sample.</param>
    /// <param name="alpha">The opacity sample.</param>
    /// <param name="matte">The corresponding matte component, or zero.</param>
    /// <returns>The straight component.</returns>
    private static byte Restore(int sample, int alpha, int matte)
    {
        const int HalfDivisor = 2;
        return alpha == 0 ? (byte)0 : (byte)Math.Clamp(((sample * byte.MaxValue) - (matte * (byte.MaxValue - alpha)) + (alpha / HalfDivisor)) / alpha, 0, byte.MaxValue);
    }
}
