// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Evaluates a restricted ICC profile using the native device samples before rounding the display bytes.</summary>
internal static class Jpeg2000IccRaster
{
    /// <summary>The opacity byte in the packed output pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>Converts the image to straight sRGB with unassociated opacity.</summary>
    /// <param name="samples">The native mapped and registered rows.</param>
    /// <param name="channels">The logical colour and opacity channels.</param>
    /// <param name="profile">The device curves and matrix.</param>
    /// <param name="jpx">Whether to use the JPX signed device range instead of the JP2 unsigned mapping.</param>
    /// <param name="destination">The exact display raster.</param>
    /// <param name="token">Cancels row conversion.</param>
    internal static void Write(Jpeg2000SampleRows samples, Jp2Channels channels, IccMatrixTransform profile, bool jpx, Span<byte> destination, CancellationToken token)
    {
        var matrix = new Colorants(IccSrgb.Project(profile.FirstColumn.Colorant), IccSrgb.Project(profile.GreenColumn.Colorant), IccSrgb.Project(profile.BlueColumn.Colorant));
        var rowBytes = samples.Size.Width * ImageSize.PixelBytes;
        for (var y = 0; y < samples.Size.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var opacity = channels.Opacity == 0 ? default : samples.GetChannel(channels.Opacity - 1, y);
            var inputs = new Row(samples.GetChannel(channels.Red, y), samples.GetChannel(channels.Green, y), samples.GetChannel(channels.Blue, y), opacity, jpx);
            WriteRow(inputs, matrix, profile, channels, destination.Slice(y * rowBytes, rowBytes), token);
        }
    }

    /// <summary>Normalizes a signed JPX device code against its positive maximum (T.801 M.11.7.2).</summary>
    /// <param name="channel">The mapped device channel.</param>
    /// <param name="column">The output column.</param>
    /// <param name="jpx">Whether signed samples use the JPX signed range.</param>
    /// <returns>The normalized device input.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static double DeviceUnit(Jpeg2000RowChannel channel, int column, bool jpx) => jpx && channel.Bias != 0
        ? Math.Clamp(channel.Read(column) / (double)Math.Max(1, channel.Bias - 1), 0, 1)
        : Unit(channel, column);

    /// <summary>Applies the device curves before converting the pixel into the display space.</summary>
    /// <param name="inputs">The native device channels.</param>
    /// <param name="matrix">The projected D50 colorants.</param>
    /// <param name="profile">The restricted profile supplying the device curves.</param>
    /// <param name="channels">Whether opacity is present and associated.</param>
    /// <param name="destination">The exact output row.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void WriteRow(Row inputs, in Colorants matrix, IccMatrixTransform profile, Jp2Channels channels, Span<byte> destination, CancellationToken token)
    {
        const double Round = 0.5;
        var x = 0;
        while (!destination.IsEmpty)
        {
            Jpeg2000RowWriter.CheckCancellation(x, token);
            var alpha = channels.Opacity == 0 ? 1.0 : Unit(inputs.Opacity, x);
            if (channels.Premultiplied && alpha == 0)
            {
                destination[..ImageSize.PixelBytes].Clear();
            }
            else
            {
                var opacity = channels.Premultiplied ? 1 / alpha : 1;
                var red = Math.Min(1, DeviceUnit(inputs.Red, x, inputs.Jpx) * opacity);
                if (profile.ChannelCount == 1)
                {
                    destination[..PackedRedGreenBlueSamples.PixelBytes].Fill(IccSrgbTransfer.Encode(profile.EvaluateGray(red).Y));
                }
                else
                {
                    var green = Math.Min(1, DeviceUnit(inputs.Green, x, inputs.Jpx) * opacity);
                    var blue = Math.Min(1, DeviceUnit(inputs.Blue, x, inputs.Jpx) * opacity);
                    var linear = (matrix.Red * profile.FirstColumn.Curve.Evaluate(red))
                        + (matrix.Green * profile.GreenColumn.Curve.Evaluate(green))
                        + (matrix.Blue * profile.BlueColumn.Curve.Evaluate(blue));
                    IccSrgb.WriteLinearRedGreenBlue(linear, destination);
                }

                destination[Alpha] = (byte)((alpha * byte.MaxValue) + Round);
            }

            destination = destination[ImageSize.PixelBytes..];
            x++;
        }
    }

    /// <summary>Normalizes a device code without reducing its source precision.</summary>
    /// <param name="channel">The mapped device channel.</param>
    /// <param name="x">The output column.</param>
    /// <returns>The normalized device input.</returns>
    private static double Unit(Jpeg2000RowChannel channel, int x) => channel.Magnitude(x) / (double)channel.Maximum;

    /// <summary>The columns of the source matrix projected into linear sRGB.</summary>
    /// <param name="Red">The red device colorant.</param>
    /// <param name="Green">The green device colorant.</param>
    /// <param name="Blue">The blue device colorant.</param>
    private readonly record struct Colorants(Vector256<double> Red, Vector256<double> Green, Vector256<double> Blue);

    /// <summary>The device and optional opacity samples for one output row.</summary>
    /// <param name="red">The red or neutral channel.</param>
    /// <param name="green">The green channel.</param>
    /// <param name="blue">The blue channel.</param>
    /// <param name="opacity">The optional opacity channel.</param>
    /// <param name="jpx">Whether the device channels use the JPX signed range.</param>
    private readonly ref struct Row(Jpeg2000RowChannel red, Jpeg2000RowChannel green, Jpeg2000RowChannel blue, Jpeg2000RowChannel opacity, bool jpx)
    {
        /// <summary>Gets the red or neutral device samples.</summary>
        internal Jpeg2000RowChannel Red { get; } = red;

        /// <summary>Gets the green device samples.</summary>
        internal Jpeg2000RowChannel Green { get; } = green;

        /// <summary>Gets the blue device samples.</summary>
        internal Jpeg2000RowChannel Blue { get; } = blue;

        /// <summary>Gets the optional opacity samples.</summary>
        internal Jpeg2000RowChannel Opacity { get; } = opacity;

        /// <summary>Gets whether a signed device maximum is defined by JPX.</summary>
        internal bool Jpx { get; } = jpx;
    }
}
