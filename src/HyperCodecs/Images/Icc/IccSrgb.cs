// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Converts device RGBA8 through a restricted ICC matrix or monochrome profile to sRGB.</summary>
internal static class IccSrgb
{
    /// <summary>The number of addressable samples in an eight-bit channel.</summary>
    private const int Samples = byte.MaxValue + 1;

    /// <summary>The number of columns in a red-green-blue device profile.</summary>
    private const int RedGreenBlueChannels = 3;

    /// <summary>The number of packed samples following red in one 32-bit pixel.</summary>
    private const int GreenShift = 8;

    /// <summary>The bit offset of the blue sample.</summary>
    private const int BlueShift = GreenShift + GreenShift;

    /// <summary>The bit offset of alpha.</summary>
    private const int AlphaShift = BlueShift + GreenShift;

    /// <summary>The mask that extracts the straight or premultiplied opacity without changing it.</summary>
    private const uint AlphaMask = (uint)byte.MaxValue << AlphaShift;

    /// <summary>The multiplier that repeats a neutral sample in the three colour bytes.</summary>
    private const uint GrayMultiplier = 0x00010101;

    /// <summary>The reciprocal of the maximum unsigned device sample.</summary>
    private const double Unit = 1.0 / byte.MaxValue;

    /// <summary>The combined Bradford adaptation and sRGB primary matrix (T.800 J.9.3, equation J-7).</summary>
    private static readonly IccRedGreenBlueMatrix D50ToLinear = new(new(3.1337, -0.9785, 0.0720), new(-1.6173, 1.9162, -0.2290), new(-0.4907, 0.0334, 1.4056));

    /// <summary>Converts a packed raster in place, recovering straight colour before applying the profile.</summary>
    /// <param name="transform">The borrowed ICC device transform into D50 XYZ.</param>
    /// <param name="raster">Exactly the complete device RGBA8 raster, with neutral input repeated across red-green-blue.</param>
    /// <param name="width">The pixel width used to poll cancellation at row boundaries.</param>
    /// <param name="premultiplied">Whether input colour is associated with opacity.</param>
    /// <param name="token">Cancels conversion.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Apply(scoped in IccMatrixTransform transform, Span<byte> raster, int width, bool premultiplied, CancellationToken token)
    {
        var pixels = MemoryMarshal.Cast<byte, uint>(raster);
        if (transform.ChannelCount == 1)
        {
            ApplyGray(transform.FirstColumn.Curve, pixels, width, premultiplied, token);
        }
        else
        {
            ApplyRedGreenBlue(transform, pixels, width, premultiplied, token);
        }
    }

    /// <summary>Writes one D50 PCSXYZ value as packed sRGB bytes.</summary>
    /// <param name="xyz">The input connection-space value.</param>
    /// <param name="redGreenBlue">The three destination bytes.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteRedGreenBlue(IccXyz xyz, Span<byte> redGreenBlue)
    {
        var linear = D50ToLinear.Multiply(xyz.X, xyz.Y, xyz.Z);
        redGreenBlue[0] = IccSrgbTransfer.Encode(linear.X);
        redGreenBlue[1] = IccSrgbTransfer.Encode(linear.Y);
        redGreenBlue[RedGreenBlueChannels - 1] = IccSrgbTransfer.Encode(linear.Z);
    }

    /// <summary>Writes encoded red-green-blue bytes from the first three lanes of linear sRGB.</summary>
    /// <param name="linear">The linear red, green and blue values.</param>
    /// <param name="redGreenBlue">Receives red, green and blue.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteLinearRedGreenBlue(Vector256<double> linear, Span<byte> redGreenBlue)
    {
        redGreenBlue[0] = IccSrgbTransfer.Encode(linear.GetElement(0));
        redGreenBlue[1] = IccSrgbTransfer.Encode(linear.GetElement(1));
        redGreenBlue[RedGreenBlueChannels - 1] = IccSrgbTransfer.Encode(linear.GetElement(RedGreenBlueChannels - 1));
    }

    /// <summary>Writes one straight sRGB pixel with a separate opacity byte.</summary>
    /// <param name="xyz">The D50 connection-space colour.</param>
    /// <param name="alpha">The opacity to preserve.</param>
    /// <param name="blueGreenRedAlpha">Receives blue, green, red, then alpha.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void WriteBlueGreenRedAlpha(IccXyz xyz, byte alpha, Span<byte> blueGreenRedAlpha) => BinaryPrimitives.WriteUInt32LittleEndian(blueGreenRedAlpha, PackBlueGreenRedAlpha(xyz, alpha));

    /// <summary>Encodes straight blue, green, red and alpha as one little-endian word.</summary>
    /// <param name="xyz">The D50 connection-space colour.</param>
    /// <param name="alpha">The opacity to preserve.</param>
    /// <returns>The channels in blue-green-red-alpha byte order.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint PackBlueGreenRedAlpha(IccXyz xyz, byte alpha)
    {
        var linear = D50ToLinear.Multiply(xyz.X, xyz.Y, xyz.Z);
        return IccSrgbTransfer.Encode(linear.Z)
            | ((uint)IccSrgbTransfer.Encode(linear.Y) << GreenShift)
            | ((uint)IccSrgbTransfer.Encode(linear.X) << BlueShift)
            | ((uint)alpha << AlphaShift);
    }

    /// <summary>Encodes a projected linear sRGB colour and its opacity as one blue-green-red-alpha word.</summary>
    /// <param name="linear">The first three lanes in red, green, blue order.</param>
    /// <param name="alpha">The unchanged opacity.</param>
    /// <returns>The little-endian blue-green-red-alpha word.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static uint PackBlueGreenRedAlpha(Vector256<double> linear, byte alpha) =>
        (BinaryPrimitives.ReverseEndianness(Encode(linear)) >> GreenShift) | ((uint)alpha << AlphaShift);

    /// <summary>Projects a colour or matrix column into linear sRGB before quantization.</summary>
    /// <param name="value">A D50 XYZ colour.</param>
    /// <returns>Linear red-green-blue in the first three lanes.</returns>
    internal static Vector256<double> Project(IccXyz value)
    {
        var linear = D50ToLinear.MultiplyScalar(value.X, value.Y, value.Z);
        return Vector256.Create(linear.X, linear.Y, linear.Z, 0);
    }

    /// <summary>Converts neutral device samples along the D50 neutral axis to sRGB.</summary>
    /// <param name="curve">The device curve yielding relative luminance.</param>
    /// <param name="pixels">The native-order device and destination pixels.</param>
    /// <param name="width">The width of each row.</param>
    /// <param name="premultiplied">Whether to recover straight colour before evaluating the curve.</param>
    /// <param name="token">Cancels the conversion.</param>
    private static void ApplyGray(IccToneCurve curve, Span<uint> pixels, int width, bool premultiplied, CancellationToken token)
    {
        Span<uint> codes = stackalloc uint[Samples];
        for (var index = 0; index < codes.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            codes[index] = IccSrgbTransfer.Encode(curve.Evaluate(index * Unit)) * GrayMultiplier;
        }

        for (var offset = 0; offset < pixels.Length; offset += width)
        {
            token.ThrowIfCancellationRequested();
            var row = pixels.Slice(offset, width);
            ApplyGrayRow(curve, codes, row, premultiplied);
        }
    }

    /// <summary>Looks up the neutral colour or evaluates the curve at fractional unassociated input.</summary>
    /// <param name="curve">The device curve yielding relative luminance.</param>
    /// <param name="codes">The precomputed destination grey for each byte code.</param>
    /// <param name="pixels">The native-order device and destination pixels.</param>
    /// <param name="premultiplied">Whether colour is stored premultiplied by alpha.</param>
    private static void ApplyGrayRow(IccToneCurve curve, ReadOnlySpan<uint> codes, Span<uint> pixels, bool premultiplied)
    {
        if (!premultiplied)
        {
            for (var index = 0; index < pixels.Length; index++)
            {
                var pixel = Native(pixels[index]);
                pixels[index] = Native(codes[(byte)pixel] | (pixel & AlphaMask));
            }

            return;
        }

        for (var pixelIndex = 0; pixelIndex < pixels.Length; pixelIndex++)
        {
            var pixel = Native(pixels[pixelIndex]);
            var alpha = pixel >> AlphaShift;
            uint color = alpha switch
            {
                0 => 0,
                byte.MaxValue => codes[(byte)pixel],
                _ => IccSrgbTransfer.Encode(curve.Evaluate(DeviceSample((byte)pixel, 1.0 / alpha))) * GrayMultiplier,
            };
            pixels[pixelIndex] = Native(color | (pixel & AlphaMask));
        }
    }

    /// <summary>Combines the source and destination matrices once and caches each byte column contribution.</summary>
    /// <param name="transform">The ICC red-green-blue source profile.</param>
    /// <param name="pixels">The native-order device and destination pixels.</param>
    /// <param name="width">The width of each row.</param>
    /// <param name="premultiplied">Whether colour is stored premultiplied by alpha.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ApplyRedGreenBlue(scoped in IccMatrixTransform transform, Span<uint> pixels, int width, bool premultiplied, CancellationToken token)
    {
        var red = PrepareColumn(transform.FirstColumn);
        var green = PrepareColumn(transform.GreenColumn);
        var blue = PrepareColumn(transform.BlueColumn);
        Span<Vector256<double>> table = stackalloc Vector256<double>[RedGreenBlueChannels * Samples];
        FillColumn(red, table[..Samples], token);
        FillColumn(green, table.Slice(Samples, Samples), token);
        FillColumn(blue, table[^Samples..], token);
        var columns = new Columns(red, green, blue);

        for (var offset = 0; offset < pixels.Length; offset += width)
        {
            token.ThrowIfCancellationRequested();
            ApplyRedGreenBlueRow(pixels.Slice(offset, width), table, columns, premultiplied);
        }
    }

    /// <summary>Converts a row using SIMD addition of linear red-green-blue contributions.</summary>
    /// <param name="row">The native-order device and destination pixels.</param>
    /// <param name="table">The three lookup columns.</param>
    /// <param name="columns">The exact transfer curves used when an unassociated sample is fractional.</param>
    /// <param name="premultiplied">Whether colour is stored premultiplied by alpha.</param>
    private static void ApplyRedGreenBlueRow(Span<uint> row, ReadOnlySpan<Vector256<double>> table, scoped in Columns columns, bool premultiplied)
    {
        var red = table[..Samples];
        var green = table.Slice(Samples, Samples);
        var blue = table[^Samples..];
        if (!premultiplied)
        {
            for (var index = 0; index < row.Length; index++)
            {
                var pixel = Native(row[index]);
                var linear = red[(byte)pixel] + green[(byte)(pixel >> GreenShift)] + blue[(byte)(pixel >> BlueShift)];
                row[index] = Native(Encode(linear) | (pixel & AlphaMask));
            }

            return;
        }

        for (var pixelIndex = 0; pixelIndex < row.Length; pixelIndex++)
        {
            var pixel = Native(row[pixelIndex]);
            var alpha = pixel >> AlphaShift;
            uint color = alpha switch
            {
                0 => 0,
                byte.MaxValue => Encode(red[(byte)pixel] + green[(byte)(pixel >> GreenShift)] + blue[(byte)(pixel >> BlueShift)]),
                _ => Encode(Recover(columns, pixel, 1.0 / alpha)),
            };
            row[pixelIndex] = Native(color | (pixel & AlphaMask));
        }
    }

    /// <summary>Calculates one combined source-to-linear-sRGB colorant (T.800 equation J-9).</summary>
    /// <param name="column">The profile's curve and XYZ colorant.</param>
    /// <returns>The curve and a packed linear sRGB colorant.</returns>
    private static Column PrepareColumn(IccMatrixColumn column) => new(column.Curve, Project(column.Colorant));

    /// <summary>Evaluates the complete discrete domain of one colour curve.</summary>
    /// <param name="column">Its transfer curve and combined colour contribution.</param>
    /// <param name="table">The lookup initialized for each sample code.</param>
    /// <param name="token">Cancels table preparation.</param>
    private static void FillColumn(scoped in Column column, Span<Vector256<double>> table, CancellationToken token)
    {
        for (var index = 0; index < table.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            table[index] = column.Colorant * column.Curve.Evaluate(index * Unit);
        }
    }

    /// <summary>Unassociates the input without rounding back to a byte before the nonlinear transform.</summary>
    /// <param name="columns">The three combined source columns.</param>
    /// <param name="pixel">The little-endian associated pixel.</param>
    /// <param name="inverseAlpha">The reciprocal of the stored alpha byte.</param>
    /// <returns>The linear sRGB colour.</returns>
    private static Vector256<double> Recover(scoped in Columns columns, uint pixel, double inverseAlpha) =>
        (columns.Red.Colorant * columns.Red.Curve.Evaluate(DeviceSample((byte)pixel, inverseAlpha)))
        + (columns.Green.Colorant * columns.Green.Curve.Evaluate(DeviceSample((byte)(pixel >> GreenShift), inverseAlpha)))
        + (columns.Blue.Colorant * columns.Blue.Curve.Evaluate(DeviceSample((byte)(pixel >> BlueShift), inverseAlpha)));

    /// <summary>Clips an unassociated sample to the input domain of the profile curve.</summary>
    /// <param name="sample">The stored device sample.</param>
    /// <param name="inverseAlpha">The inverse opacity.</param>
    /// <returns>The unassociated normalized sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static double DeviceSample(byte sample, double inverseAlpha) => Math.Min(1, sample * inverseAlpha);

    /// <summary>Quantizes the three linear channels into the low bytes of a red-green-blue-alpha value.</summary>
    /// <param name="linear">The linear red, green and blue contributions.</param>
    /// <returns>The packed sRGB result without alpha.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Encode(Vector256<double> linear)
    {
        const int BlueLane = RedGreenBlueChannels - 1;
        return IccSrgbTransfer.Encode(linear.GetElement(0))
            | ((uint)IccSrgbTransfer.Encode(linear.GetElement(1)) << GreenShift)
            | ((uint)IccSrgbTransfer.Encode(linear.GetElement(BlueLane)) << BlueShift);
    }

    /// <summary>Switches between native and little-endian packed red-green-blue-alpha values.</summary>
    /// <param name="pixel">The packed sample word.</param>
    /// <returns>The same bytes in the opposite byte order when required.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static uint Native(uint pixel) => NativeWords.Reorder(pixel);

    /// <summary>One tone response and its projected sRGB colorant.</summary>
    /// <param name="curve">The ICC curve.</param>
    /// <param name="colorant">The three projected linear channels.</param>
    private readonly ref struct Column(IccToneCurve curve, Vector256<double> colorant)
    {
        /// <summary>Gets the source curve.</summary>
        internal IccToneCurve Curve { get; } = curve;

        /// <summary>Gets the packed linear sRGB colorant.</summary>
        internal Vector256<double> Colorant { get; } = colorant;
    }

    /// <summary>The projected red, green and blue entries.</summary>
    /// <param name="red">The red contribution.</param>
    /// <param name="green">The green contribution.</param>
    /// <param name="blue">The blue contribution.</param>
    private readonly ref struct Columns(Column red, Column green, Column blue)
    {
        /// <summary>Gets the contribution and curve for red.</summary>
        internal Column Red { get; } = red;

        /// <summary>Gets the contribution and curve for green.</summary>
        internal Column Green { get; } = green;

        /// <summary>Gets the contribution and curve for blue.</summary>
        internal Column Blue { get; } = blue;
    }
}
