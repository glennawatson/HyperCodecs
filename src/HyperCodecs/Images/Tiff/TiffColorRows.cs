// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Converts decoded TIFF samples to packed straight-alpha RGBA8.</summary>
internal static class TiffColorRows
{
    /// <summary>The second non-red channel of a color pixel.</summary>
    private const int Blue = 2;

    /// <summary>The black channel of a cyan-magenta-yellow-black pixel.</summary>
    private const int BlackInk = 3;

    /// <summary>Writes the requested visible row, excluding storage padding.</summary>
    /// <param name="data">One decompressed TIFF segment.</param>
    /// <param name="layout">The numerical pixel layout and optional red-green-blue palette.</param>
    /// <param name="planeBytes">The number of bytes between planes.</param>
    /// <param name="rowOffset">The row's starting byte within each plane.</param>
    /// <param name="output">The visible red-green-blue-alpha row.</param>
    /// <param name="conversion">The precision rule for converting samples and alpha.</param>
    internal static void Write(ReadOnlySpan<byte> data, TiffPageLayout layout, int planeBytes, int rowOffset, Span<byte> output, TiffRasterConversion conversion)
    {
        var width = output.Length / ImageSize.PixelBytes;
        var format = layout.Samples;
        if (format.Photo == TiffPhotometric.RedGreenBlue && format.Bits == TiffSampleLayout.ByteBits
            && format.Format == TiffSampleLayout.UnsignedInteger && TryWriteRedGreenBlue(data, format, planeBytes, rowOffset, output))
        {
            return;
        }

        WriteGeneric(new(data, format, planeBytes, rowOffset, conversion), format, layout.Palette, output, width);
    }

    /// <summary>Writes opaque samples directly to RGB24 without a fourth byte per pixel.</summary>
    /// <param name="samples">The segment reader positioned at the current row.</param>
    /// <param name="format">The stored sample layout.</param>
    /// <param name="palette">The colour map, if indexed.</param>
    /// <param name="output">The visible RGB24 row.</param>
    internal static void WriteRedGreenBlue(TiffSampleReader samples, TiffSampleLayout format, TiffIntegerField palette, Span<byte> output)
    {
        for (var x = 0; !output.IsEmpty; x++)
        {
            WriteColor(samples, x, format.Photo, palette, output[..TiffRedGreenBlue8.Components]);
            output = output[TiffRedGreenBlue8.Components..];
        }
    }

    /// <summary>Packs byte red-green-blue samples that require no colour or alpha arithmetic.</summary>
    /// <param name="data">The decoded segment.</param>
    /// <param name="format">The red-green-blue sample layout.</param>
    /// <param name="planeBytes">The spacing between consecutive planes.</param>
    /// <param name="rowOffset">The row's offset in a plane or interleaved strip.</param>
    /// <param name="output">The visible packed row.</param>
    /// <returns>True if the row was packed directly.</returns>
    private static bool TryWriteRedGreenBlue(ReadOnlySpan<byte> data, TiffSampleLayout format, int planeBytes, int rowOffset, Span<byte> output)
    {
        var width = output.Length / ImageSize.PixelBytes;
        if (format.Planar && !format.Associated)
        {
            var red = data.Slice(rowOffset, width);
            var green = data.Slice(rowOffset + planeBytes, width);
            var blue = data.Slice(rowOffset + (Blue * planeBytes), width);
            var alpha = format.Alpha < 0 ? [] : data.Slice(rowOffset + (format.Alpha * planeBytes), width);
            PlanarRedGreenBlueAlpha8.Write(red, green, blue, alpha, output);
            return true;
        }

        if (format.Planar)
        {
            return false;
        }

        if (format.Samples == TiffRedGreenBlue8.Components)
        {
            TiffRedGreenBlue8.Expand(data.Slice(rowOffset, width * TiffRedGreenBlue8.Components), output);
            return true;
        }

        if (format.Samples != ImageSize.PixelBytes || format.Alpha != TiffRedGreenBlue8.Components || format.Associated)
        {
            return false;
        }

        data.Slice(rowOffset, output.Length).CopyTo(output);
        return true;
    }

    /// <summary>Converts non-contiguous or non-RGB8 samples.</summary>
    /// <param name="samples">The segment reader positioned at the current row.</param>
    /// <param name="format">The format of the stored samples.</param>
    /// <param name="palette">The color map, if indexed.</param>
    /// <param name="output">The visible red-green-blue-alpha row.</param>
    /// <param name="width">The number of visible pixels.</param>
    private static void WriteGeneric(TiffSampleReader samples, TiffSampleLayout format, TiffIntegerField palette, Span<byte> output, int width)
    {
        for (var x = 0; x < width; x++)
        {
            var alpha = format.Alpha < 0 ? byte.MaxValue : samples.Channel(x, format.Alpha);
            var pixel = output.Slice(x * ImageSize.PixelBytes, ImageSize.PixelBytes);
            WritePixel(samples, x, format, palette, pixel, alpha);
        }
    }

    /// <summary>Converts a single pixel using the TIFF photometric interpretation.</summary>
    /// <param name="samples">The row's sample reader.</param>
    /// <param name="x">The pixel column.</param>
    /// <param name="format">The declared sample interpretation.</param>
    /// <param name="palette">The color map, if indexed.</param>
    /// <param name="pixel">The four red-green-blue-alpha destination bytes.</param>
    /// <param name="alpha">The normalized alpha channel, if present.</param>
    private static void WritePixel(TiffSampleReader samples, int x, TiffSampleLayout format, TiffIntegerField palette, Span<byte> pixel, byte alpha)
    {
        if (format.Photo == TiffPhotometric.Mask)
        {
            pixel.Fill(byte.MaxValue);
            pixel[^1] = samples.Channel(x, 0);
            return;
        }

        if (format.Photo == TiffPhotometric.CieLab)
        {
            WriteLab(samples, x, pixel, format, alpha);
            return;
        }

        var colors = pixel[..^1];
        WriteColor(samples, x, format.Photo, palette, colors);
        if (format.Associated)
        {
            Unassociate(colors, alpha, samples.Conversion);
        }

        pixel[^1] = alpha;
    }

    /// <summary>Writes the first three channels using the declared TIFF colour model.</summary>
    /// <param name="samples">The row's sample reader.</param>
    /// <param name="x">The pixel column.</param>
    /// <param name="photometric">The TIFF colour interpretation.</param>
    /// <param name="palette">The colour map, if indexed.</param>
    /// <param name="colors">The packed red-green-blue channels.</param>
    private static void WriteColor(TiffSampleReader samples, int x, TiffPhotometric photometric, TiffIntegerField palette, Span<byte> colors)
    {
        switch (photometric)
        {
            case TiffPhotometric.RedGreenBlue:
            {
                colors[0] = samples.Channel(x, 0);
                colors[1] = samples.Channel(x, 1);
                colors[Blue] = samples.Channel(x, Blue);
                break;
            }

            case TiffPhotometric.Palette:
            {
                WritePalette((int)samples.Raw(x, 0), palette, colors);
                break;
            }

            case TiffPhotometric.Separated:
            {
                WriteCyanMagentaYellowBlack(samples, x, colors);
                break;
            }

            default:
            {
                var gray = samples.Channel(x, 0);
                colors.Fill(photometric == TiffPhotometric.WhiteIsZero ? (byte)(byte.MaxValue - gray) : gray);
                break;
            }
        }
    }

    /// <summary>Looks up an index in the three planar ranges of 16-bit TIFF palette values.</summary>
    /// <param name="index">The stored palette index.</param>
    /// <param name="palette">The color map.</param>
    /// <param name="pixel">The destination pixel.</param>
    /// <exception cref="InvalidDataException">The color map contains a value larger than 16 bits.</exception>
    private static void WritePalette(int index, TiffIntegerField palette, Span<byte> pixel)
    {
        var colors = palette.Count / TiffRedGreenBlue8.Components;
        for (var channel = 0; channel < TiffRedGreenBlue8.Components; channel++)
        {
            var sample = palette.Get((channel * colors) + index);
            if (sample > ushort.MaxValue)
            {
                throw new InvalidDataException("TIFF color map values must be 16-bit.");
            }

            pixel[channel] = (byte)(sample >> TiffSampleLayout.ByteBits);
        }
    }

    /// <summary>Approximates sRGB without a color profile using multiplicative cyan-magenta-yellow-black inks.</summary>
    /// <param name="samples">The row's sample reader.</param>
    /// <param name="x">The pixel column.</param>
    /// <param name="pixel">The destination pixel.</param>
    private static void WriteCyanMagentaYellowBlack(TiffSampleReader samples, int x, Span<byte> pixel)
    {
        var black = byte.MaxValue - samples.Channel(x, BlackInk);
        var bias = TiffCyanMagentaYellowBlack8.Bias(samples.Conversion);
        for (var channel = 0; channel < TiffRedGreenBlue8.Components; channel++)
        {
            pixel[channel] = TiffCyanMagentaYellowBlack8.Scale(samples.Channel(x, channel), black, bias);
        }
    }

    /// <summary>Passes raw lightness and signed chromatic channels to the CIE conversion.</summary>
    /// <param name="samples">The row's sample reader.</param>
    /// <param name="x">The pixel column.</param>
    /// <param name="pixel">The destination pixel.</param>
    /// <param name="format">The layout of the CIELAB page.</param>
    /// <param name="alpha">The normalized alpha channel.</param>
    private static void WriteLab(TiffSampleReader samples, int x, Span<byte> pixel, TiffSampleLayout format, byte alpha)
    {
        Span<byte> components = stackalloc byte[TiffLabColor.ColorSamples];
        for (var channel = 0; channel < format.ColorSamples; channel++)
        {
            components[channel] = (byte)samples.Raw(x, channel);
        }

        TiffLabColor.WritePixel(components, pixel, format.ColorSamples, alpha, format.Associated);
    }

    /// <summary>Restores straight color components from premultiplied RGBA8.</summary>
    /// <param name="colors">The encoded color components.</param>
    /// <param name="alpha">The encoded alpha component.</param>
    /// <param name="conversion">The rule for restoring straight colors.</param>
    private static void Unassociate(Span<byte> colors, byte alpha, TiffRasterConversion conversion)
    {
        const int Half = 2;
        if (alpha == 0)
        {
            if (conversion == TiffRasterConversion.Nearest)
            {
                colors.Clear();
            }

            return;
        }

        var bias = conversion == TiffRasterConversion.Nearest ? alpha / Half : 0;
        foreach (ref var color in colors)
        {
            color = (byte)Math.Min(byte.MaxValue, ((color * byte.MaxValue) + bias) / alpha);
        }
    }
}
