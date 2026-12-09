// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.JpegXs;

/// <summary>Decodes grayscale JPEG XS and JPEG XS with the reversible RGB transform.</summary>
internal static class JpegXsImage
{
    /// <summary>The number of components in a transformed RGB image.</summary>
    internal const int RedGreenBlueComponents = 3;

    /// <summary>The sampling factors for a full-resolution component.</summary>
    private const byte FullSampling = 0x11;

    /// <summary>The component transform for reversible RGB.</summary>
    private const int RedGreenBlueTransform = 1;

    /// <summary>The shift for the inverse RGB transform's green correction.</summary>
    private const int GreenShift = 2;

    /// <summary>The number of bytes in the blue channel's output offset.</summary>
    private const int BlueOffset = 2;

    /// <summary>The number of bytes in the alpha channel's output offset.</summary>
    private const int AlphaOffset = 3;

    /// <summary>The maximum supported wavelet precision.</summary>
    private const int MaximumPrecision = 20;

    /// <summary>The maximum supported fractional precision.</summary>
    private const int MaximumFractional = 8;

    /// <summary>The reserved bits in the picture coding flags.</summary>
    private const int ReservedFlags = 0x2A;

    /// <summary>The shift to the green byte in a packed little-endian pixel.</summary>
    private const int GreenPackShift = 8;

    /// <summary>The shift to the blue byte in a packed little-endian pixel.</summary>
    private const int BluePackShift = 16;

    /// <summary>The alpha byte in a packed opaque little-endian pixel.</summary>
    private const int OpaquePixel = unchecked((int)0xFF000000);

    /// <summary>Decodes a supported JPEG XS codestream into packed RGBA8.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="destination">The caller's output buffer.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>The decoded image dimensions.</returns>
    /// <exception cref="InvalidDataException">The declared codestream length does not match its size.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too small for the image.</exception>
    internal static ImageSize Decode(ReadOnlySpan<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var layout = JpegXsHeader.Read(source, cancellationToken);
        var picture = layout.Picture;
        if (picture.CodestreamBytes != 0 && picture.CodestreamBytes != (uint)source.Length)
        {
            throw new InvalidDataException("Invalid JPEG XS codestream length.");
        }

        var depth = ValidateLayout(source, layout);
        var byteCount = picture.Size.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, byteCount, nameof(destination));

        Span<JpegXsBand> bands = stackalloc JpegXsBand[JpegXsWavelet.MaximumBands];
        bands = bands[..JpegXsWavelet.BandCount(picture)];
        Span<ImageSize> stages = stackalloc ImageSize[JpegXsWavelet.MaximumStages];
        JpegXsWavelet.Build(picture, bands, stages);
        var pixelCount = picture.Size.Width * picture.Size.Height;
        var planeCount = pixelCount * picture.Components;
        var scratchLength = Math.Max(picture.Size.Width, picture.Size.Height);
        var workspace = ArrayPool<int>.Shared.Rent(planeCount + scratchLength);
        try
        {
            var planes = workspace.AsSpan(0, planeCount);
            var scratch = workspace.AsSpan(planeCount, scratchLength);
            JpegXsPackets.Decode(source, layout, bands, planes, cancellationToken);
            for (var component = 0; component < picture.Components; component++)
            {
                JpegXsWavelet.Reconstruct(planes.Slice(component * pixelCount, pixelCount), picture, stages, scratch, cancellationToken);
            }

            WritePixels(planes, destination[..byteCount], picture, depth, cancellationToken);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(workspace);
        }

        return picture.Size;
    }

    /// <summary>Checks that the codestream uses supported geometry and coding tools.</summary>
    /// <param name="source">The codestream.</param>
    /// <param name="layout">The picture parameters and table locations.</param>
    /// <returns>The component depth.</returns>
    /// <exception cref="NotSupportedException">The codestream uses unsupported geometry or coding tools.</exception>
    private static int ValidateLayout(ReadOnlySpan<byte> source, in JpegXsLayout layout)
    {
        var picture = layout.Picture;
        var tables = layout.Tables;
        if (picture.PrecinctWidth != 0 || picture.Coding.SliceMode != 0 || tables.HasOptionalCoding
            || !SupportsTransform(picture))
        {
            throw new NotSupportedException("The JPEG XS codestream uses an unsupported colour transform, layout or coding tool.");
        }

        var components = source.Slice(tables.ComponentsOffset, picture.Components * JpegXsHeader.PairSize);
        var depth = components[0];
        for (var index = 0; index < components.Length; index += JpegXsHeader.PairSize)
        {
            if (components[index] != depth || components[index + 1] != FullSampling)
            {
                throw new NotSupportedException("JPEG XS component subsampling and mixed precision are not supported.");
            }
        }

        ValidateCoding(layout, depth);
        return depth;
    }

    /// <summary>Identifies component layouts whose channel order is known.</summary>
    /// <param name="picture">The picture parameters.</param>
    /// <returns>Whether the codestream identifies grayscale or transformed RGB.</returns>
    private static bool SupportsTransform(in JpegXsPicture picture) =>
        (picture.Components == 1 && picture.Coding.Transform == 0)
        || (picture.Components == RedGreenBlueComponents && picture.Coding.Transform == RedGreenBlueTransform);

    /// <summary>Rejects invalid wavelet precision, packet flags and weight count.</summary>
    /// <param name="layout">The picture parameters and table locations.</param>
    /// <param name="depth">The component depth.</param>
    /// <exception cref="InvalidDataException">The precision, coding flags, or weight table length are invalid.</exception>
    private static void ValidateCoding(in JpegXsLayout layout, int depth)
    {
        var picture = layout.Picture;
        var coding = picture.Coding;
        if (coding.Precision < depth || coding.Precision > MaximumPrecision || coding.Fractional > MaximumFractional
            || (coding.Flags & ReservedFlags) != 0)
        {
            throw new InvalidDataException("Invalid JPEG XS precision or coding flags.");
        }

        if (layout.Tables.WeightsLength != JpegXsWavelet.BandCount(picture) * picture.Components * JpegXsHeader.PairSize)
        {
            throw new InvalidDataException("Invalid JPEG XS weight table length.");
        }
    }

    /// <summary>Applies the inverse colour transform and writes packed pixels.</summary>
    /// <param name="planes">The reconstructed component planes.</param>
    /// <param name="destination">The packed RGBA8 output.</param>
    /// <param name="picture">The picture parameters.</param>
    /// <param name="depth">The component depth.</param>
    /// <param name="cancellationToken">Cancels pixel conversion.</param>
    private static void WritePixels(ReadOnlySpan<int> planes, Span<byte> destination, in JpegXsPicture picture, int depth, CancellationToken cancellationToken)
    {
        var width = picture.Size.Width;
        var pixelCount = width * picture.Size.Height;
        var precision = picture.Coding.Precision;
        var scaling = new JpegXsScaling(precision - depth, 1 << (precision - 1), (1 << depth) - 1);
        for (var row = 0; row < picture.Size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var offset = row * width;
            var output = destination.Slice(offset * ImageSize.PixelBytes, width * ImageSize.PixelBytes);
            var first = planes.Slice(offset, width);
            if (picture.Coding.Transform == RedGreenBlueTransform)
            {
                var second = planes.Slice(pixelCount + offset, width);
                var third = planes.Slice((pixelCount << 1) + offset, width);
                WriteRedGreenBlue(first, second, third, output, scaling);
            }
            else
            {
                WriteGray(first, output, scaling);
            }
        }
    }

    /// <summary>Writes one row of reconstructed grayscale samples.</summary>
    /// <param name="row">The grayscale samples.</param>
    /// <param name="destination">The output pixels.</param>
    /// <param name="scaling">The precision and range to convert.</param>
    private static void WriteGray(ReadOnlySpan<int> row, Span<byte> destination, JpegXsScaling scaling)
    {
        for (var index = 0; index < row.Length; index++)
        {
            var value = Scale(row[index], scaling);
            var offset = index * ImageSize.PixelBytes;
            destination[offset] = value;
            destination[offset + 1] = value;
            destination[offset + BlueOffset] = value;
            destination[offset + AlphaOffset] = byte.MaxValue;
        }
    }

    /// <summary>Writes one row of transformed RGB samples.</summary>
    /// <param name="luminance">The transformed green-weighted component.</param>
    /// <param name="blueDifference">The blue minus green component.</param>
    /// <param name="redDifference">The red minus green component.</param>
    /// <param name="destination">The output pixels.</param>
    /// <param name="scaling">The precision and range to convert.</param>
    private static void WriteRedGreenBlue(
        ReadOnlySpan<int> luminance,
        ReadOnlySpan<int> blueDifference,
        ReadOnlySpan<int> redDifference,
        Span<byte> destination,
        JpegXsScaling scaling)
    {
        var start = Vector.IsHardwareAccelerated && BitConverter.IsLittleEndian && scaling.Maximum == byte.MaxValue
            ? WriteRedGreenBlueVectors(luminance, blueDifference, redDifference, MemoryMarshal.Cast<byte, int>(destination), scaling)
            : 0;
        for (var index = start; index < luminance.Length; index++)
        {
            var blue = blueDifference[index];
            var red = redDifference[index];
            var green = luminance[index] - ((blue + red) >> GreenShift);
            var offset = index * ImageSize.PixelBytes;
            destination[offset] = Scale(green + red, scaling);
            destination[offset + 1] = Scale(green, scaling);
            destination[offset + BlueOffset] = Scale(green + blue, scaling);
            destination[offset + AlphaOffset] = byte.MaxValue;
        }
    }

    /// <summary>Writes complete vectors of eight-bit transformed RGB samples.</summary>
    /// <param name="luminance">The transformed green-weighted component.</param>
    /// <param name="blueDifference">The blue minus green component.</param>
    /// <param name="redDifference">The red minus green component.</param>
    /// <param name="destination">The packed little-endian output pixels.</param>
    /// <param name="scaling">The precision and range to convert.</param>
    /// <returns>The number of written pixels.</returns>
    private static int WriteRedGreenBlueVectors(
        ReadOnlySpan<int> luminance,
        ReadOnlySpan<int> blueDifference,
        ReadOnlySpan<int> redDifference,
        Span<int> destination,
        JpegXsScaling scaling)
    {
        var limit = luminance.Length - Vector<int>.Count;
        var offset = new Vector<int>(scaling.Offset + ((1 << scaling.Shift) >> 1));
        var maximum = new Vector<int>(byte.MaxValue);
        var opaque = new Vector<int>(OpaquePixel);
        var index = 0;
        for (; index <= limit; index += Vector<int>.Count)
        {
            var blue = new Vector<int>(blueDifference[index..]);
            var red = new Vector<int>(redDifference[index..]);
            var green = new Vector<int>(luminance[index..]) - ((blue + red) >> GreenShift) + offset;
            var greenSample = Vector.Min(Vector.Max(green >> scaling.Shift, Vector<int>.Zero), maximum);
            var redSample = Vector.Min(Vector.Max((green + red) >> scaling.Shift, Vector<int>.Zero), maximum);
            var blueSample = Vector.Min(Vector.Max((green + blue) >> scaling.Shift, Vector<int>.Zero), maximum);
            var pixels = redSample | (greenSample << GreenPackShift) | (blueSample << BluePackShift) | opaque;
            pixels.CopyTo(destination[index..]);
        }

        return index;
    }

    /// <summary>Rounds a signed coefficient to an unsigned eight-bit sample.</summary>
    /// <param name="value">The reconstructed signed coefficient.</param>
    /// <param name="scaling">The precision and range to convert.</param>
    /// <returns>The unsigned output sample.</returns>
    private static byte Scale(int value, JpegXsScaling scaling)
    {
        var sample = Math.Clamp((value + scaling.Offset + ((1 << scaling.Shift) >> 1)) >> scaling.Shift, 0, scaling.Maximum);
        return (byte)(((sample * byte.MaxValue) + (scaling.Maximum >> 1)) / scaling.Maximum);
    }
}
