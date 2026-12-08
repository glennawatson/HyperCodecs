// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Renders JPX e-sRGB and ROMM RGB to a straight sRGB raster.</summary>
internal static class Jpeg2000ExtendedRedGreenBlueRaster
{
    /// <summary>The alpha byte in a packed output pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>The blue byte in a packed output pixel.</summary>
    private const int BlueIndex = PackedRedGreenBlueSamples.PixelBytes - 1;

    /// <summary>The ROMM RGB inverse transfer's linear toe divisor.</summary>
    private const double RommToe = 16;

    /// <summary>The encoded break point in the ROMM RGB inverse transfer.</summary>
    private const double RommBreak = 1.0 / 32;

    /// <summary>The ROMM RGB inverse transfer's exponent.</summary>
    private const double RommGamma = 1.8;

    /// <summary>One native unsigned e-sRGB code range expressed in sRGB byte units (PIMA 7667 A.3).</summary>
    private const int ExtendedScale = 512;

    /// <summary>The e-sRGB black offset in sRGB byte units.</summary>
    private const int ExtendedBlack = 192;

    /// <summary>The ROMM red colorant projected from D50 PCS to linear sRGB.</summary>
    private static readonly Vector256<double> RommRed = IccSrgb.Project(new(0.7977, 0.2880, 0));

    /// <summary>The ROMM green colorant projected from D50 PCS to linear sRGB.</summary>
    private static readonly Vector256<double> RommGreen = IccSrgb.Project(new(0.1352, 0.7119, 0));

    /// <summary>The ROMM blue colorant projected from D50 PCS to linear sRGB.</summary>
    private static readonly Vector256<double> RommBlue = IccSrgb.Project(new(0.0313, 0.0001, 0.8249));

    /// <summary>Maps the declared device codes and shared opacity without quantizing the native planes first.</summary>
    /// <param name="samples">The mapped and registered native rows.</param>
    /// <param name="channels">The colour space and channel associations.</param>
    /// <param name="destination">The exact RGBA output.</param>
    /// <param name="token">Cancels colour conversion.</param>
    internal static void Write(scoped Jpeg2000SampleRows samples, Jp2Channels channels, Span<byte> destination, CancellationToken token)
    {
        var width = samples.Size.Width;
        var rowBytes = width * ImageSize.PixelBytes;
        var romm = channels.ColorSpace == Jpeg2000ColorSpace.RommRedGreenBlue;
        var straightExtended = !romm && !channels.Premultiplied;
        for (var row = 0; row < samples.Size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            var opacity = channels.Opacity == 0 ? default : samples.GetChannel(channels.Opacity - 1, row);
            var red = Prepare(samples.GetChannel(channels.Red, row), width, romm);
            var green = Prepare(samples.GetChannel(channels.Green, row), width, romm);
            var blue = Prepare(samples.GetChannel(channels.Blue, row), width, romm);
            var channelsInRow = new Row(red, green, blue, opacity);
            var target = destination.Slice(row * rowBytes, rowBytes);
            if (straightExtended)
            {
                WriteStraightExtendedRow(channelsInRow, target, token);
                continue;
            }

            WriteRow(channelsInRow, romm, channels.Premultiplied, target, token);
        }
    }

    /// <summary>Removes associated opacity in code space before applying the selected colour conversion.</summary>
    /// <param name="source">The device channels and optional alpha.</param>
    /// <param name="romm">Whether to convert from ROMM RGB rather than e-sRGB.</param>
    /// <param name="premultiplied">Whether opacity was applied to the native codes.</param>
    /// <param name="destination">The RGBA row.</param>
    /// <param name="token">Cancels the row conversion.</param>
    private static void WriteRow(scoped Row source, bool romm, bool premultiplied, Span<byte> destination, CancellationToken token)
    {
        const double Half = 0.5;
        for (var column = 0; !destination.IsEmpty; column++)
        {
            Jpeg2000RowWriter.CheckCancellation(column, token);
            var opacity = source.Opacity.Maximum == 0 ? 1.0 : source.Opacity.Magnitude(column) / (double)source.Opacity.Maximum;
            if (premultiplied && opacity == 0)
            {
                destination[..ImageSize.PixelBytes].Clear();
            }
            else
            {
                var unassociate = premultiplied ? 1 / opacity : 1;
                if (romm)
                {
                    WriteRommPixel(source, column, unassociate, destination);
                }
                else
                {
                    destination[0] = DisplayCode(source.Red.Code(column, unassociate));
                    destination[1] = DisplayCode(source.Green.Code(column, unassociate));
                    destination[BlueIndex] = DisplayCode(source.Blue.Code(column, unassociate));
                }

                destination[Alpha] = (byte)((opacity * byte.MaxValue) + Half);
            }

            destination = destination[ImageSize.PixelBytes..];
        }
    }

    /// <summary>Applies e-sRGB's independent channel transforms without an opacity calculation per color.</summary>
    /// <param name="source">The native channels and optional straight opacity.</param>
    /// <param name="destination">The RGBA row.</param>
    /// <param name="token">Cancels the row conversion.</param>
    private static void WriteStraightExtendedRow(scoped Row source, Span<byte> destination, CancellationToken token)
    {
        var width = destination.Length / ImageSize.PixelBytes;
        source.Red.WriteByteLane(destination, width, token);
        source.Green.WriteByteLane(destination[1..], width, token);
        source.Blue.WriteByteLane(destination[BlueIndex..], width, token);
        if (source.Opacity.Maximum != 0)
        {
            Jpeg2000RowWriter.WriteSingle(source.Opacity, destination[Alpha..], ImageSize.PixelBytes, token);
            return;
        }

        for (var column = 0; column < width; column++)
        {
            Jpeg2000RowWriter.CheckCancellation(column, token);
            destination[(column * ImageSize.PixelBytes) + Alpha] = byte.MaxValue;
        }
    }

    /// <summary>Rounds an e-sRGB display value and clips it to the byte range.</summary>
    /// <param name="code">The straight code in sRGB byte units.</param>
    /// <returns>The packed display sample.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static byte DisplayCode(double code)
    {
        const double Half = 0.5;
        return (byte)Math.Clamp(code + Half, 0, byte.MaxValue);
    }

    /// <summary>Projects linearized ROMM RGB into linear sRGB before clipping to display gamut.</summary>
    /// <param name="source">The ROMM device channels.</param>
    /// <param name="column">The output column.</param>
    /// <param name="unassociate">The multiplier that recovers the straight device code.</param>
    /// <param name="destination">The packed output pixel.</param>
    private static void WriteRommPixel(scoped Row source, int column, double unassociate, Span<byte> destination)
    {
        var red = Math.Clamp(source.Red.Code(column, unassociate), 0, 1);
        var green = Math.Clamp(source.Green.Code(column, unassociate), 0, 1);
        var blue = Math.Clamp(source.Blue.Code(column, unassociate), 0, 1);
        var linear = (RommRed * RommLinear(red)) + (RommGreen * RommLinear(green)) + (RommBlue * RommLinear(blue));
        IccSrgb.WriteLinearRedGreenBlue(linear, destination);
    }

    /// <summary>Inverts the piecewise ISO 22028-2 transfer curve.</summary>
    /// <param name="encoded">A normalized ROMM RGB code.</param>
    /// <returns>The linear device value.</returns>
    private static double RommLinear(double encoded) => encoded < RommBreak ? encoded / RommToe : Math.Pow(encoded, RommGamma);

    /// <summary>Resolves the selection path and scaling once per device channel row.</summary>
    /// <param name="channel">The native device samples and sampling grid.</param>
    /// <param name="width">The output width used to check the contiguous path.</param>
    /// <param name="romm">Whether to normalize to ROMM rather than sRGB byte units.</param>
    /// <returns>The affine code conversion and any directly addressable samples.</returns>
    private static Channel Prepare(Jpeg2000RowChannel channel, int width, bool romm)
    {
        var contiguous = channel.Palette.IsEmpty && channel.IsContiguous(width) ? channel.Samples[..width] : [];
        var unsigned = channel.Bias == 0;
        var positiveMaximum = unsigned ? channel.Maximum : Math.Max(1, channel.Bias - 1);
        if (romm)
        {
            return new(channel, contiguous, 1.0 / positiveMaximum, 0);
        }

        // In the signed JPX representation, zero denotes black instead of the unsigned PIMA offset.
        var step = ExtendedScale / (double)(channel.Maximum + 1);
        return unsigned
            ? new(channel, contiguous, step, ExtendedBlack)
            : new(channel, contiguous, (ExtendedScale - ExtendedBlack - step) / positiveMaximum, 0);
    }

    /// <summary>The three device channels and optional alpha for one display row.</summary>
    /// <param name="red">The red device codes.</param>
    /// <param name="green">The green device codes.</param>
    /// <param name="blue">The blue device codes.</param>
    /// <param name="opacity">The optional opacity codes.</param>
    private readonly ref struct Row(Channel red, Channel green, Channel blue, Jpeg2000RowChannel opacity)
    {
        /// <summary>Gets the red device row.</summary>
        internal Channel Red { get; } = red;

        /// <summary>Gets the green device row.</summary>
        internal Channel Green { get; } = green;

        /// <summary>Gets the blue device row.</summary>
        internal Channel Blue { get; } = blue;

        /// <summary>Gets the optional alpha row.</summary>
        internal Jpeg2000RowChannel Opacity { get; } = opacity;
    }

    /// <summary>A device channel row with its sample access and affine code conversion prepared.</summary>
    /// <param name="native">The original mapped row, including optional palette and registration.</param>
    /// <param name="contiguous">The directly addressable samples, or empty when mapping is needed.</param>
    /// <param name="scale">The multiplier from native codes to the target units.</param>
    /// <param name="blackOffset">The offset removed after reversing any premultiplication.</param>
    private readonly ref struct Channel(Jpeg2000RowChannel native, ReadOnlySpan<int> contiguous, double scale, double blackOffset)
    {
        /// <summary>The row used when a palette or sampling transform is required.</summary>
        private readonly Jpeg2000RowChannel _native = native;

        /// <summary>The optional directly addressable samples.</summary>
        private readonly ReadOnlySpan<int> _contiguous = contiguous;

        /// <summary>Maps one straight device code without rounding it to a display byte.</summary>
        /// <param name="column">The output column.</param>
        /// <param name="unassociate">Reciprocal opacity for a premultiplied channel, otherwise one.</param>
        /// <returns>The normalized ROMM value or the extended sRGB byte value.</returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal double Code(int column, double unassociate)
        {
            var sample = _contiguous.IsEmpty ? _native.Read(column) : _contiguous[column];
            return (sample * unassociate * scale) - blackOffset;
        }

        /// <summary>Writes one straight e-sRGB channel into the selected byte lane.</summary>
        /// <param name="destination">The output starting at the selected color byte.</param>
        /// <param name="width">The number of output pixels.</param>
        /// <param name="token">Cancels conversion of the channel.</param>
        internal void WriteByteLane(Span<byte> destination, int width, CancellationToken token)
        {
            if (_contiguous.IsEmpty)
            {
                for (var column = 0; column < width; column++)
                {
                    Jpeg2000RowWriter.CheckCancellation(column, token);
                    destination[column * ImageSize.PixelBytes] = DisplayCode((_native.Read(column) * scale) - blackOffset);
                }

                return;
            }

            for (var column = 0; column < _contiguous.Length; column++)
            {
                Jpeg2000RowWriter.CheckCancellation(column, token);
                destination[column * ImageSize.PixelBytes] = DisplayCode((_contiguous[column] * scale) - blackOffset);
            }
        }
    }
}
