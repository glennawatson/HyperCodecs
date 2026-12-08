// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Renders native JPEG 2000 samples to RGBA before narrowing colour and opacity.</summary>
internal static class Jpeg2000NativeRaster
{
    /// <summary>Decodes native planes and reuses the row converter to write the final packed raster.</summary>
    /// <param name="metadata">The bounded codestream and presentation metadata.</param>
    /// <param name="output">The selected presentation and destination.</param>
    /// <param name="wide">Whether the declared precision needs 64-bit samples.</param>
    /// <param name="token">Cancels decoding and conversion.</param>
    internal static void Decode(Jpeg2000FileMetadata metadata, Jpeg2000NativeRasterOutput output, bool wide, CancellationToken token)
    {
        var palette = metadata.PaletteSampleCount == 0 ? null : ArrayPool<long>.Shared.Rent(metadata.PaletteSampleCount);
        try
        {
            if (wide)
            {
                DecodeWide(metadata, palette, output, token);
            }
            else
            {
                DecodeNarrow(metadata, palette, output, token);
            }
        }
        finally
        {
            if (palette is not null)
            {
                ArrayPool<long>.Shared.Return(palette);
            }
        }
    }

    /// <summary>Reconstructs native samples in the 32-bit code-block path, including HTJ2K.</summary>
    /// <param name="metadata">The codestream and channel mapping.</param>
    /// <param name="palette">Caller-owned storage for a native palette.</param>
    /// <param name="output">The colour transform and packed destination.</param>
    /// <param name="token">Cancels reconstruction and conversion.</param>
    private static void DecodeNarrow(Jpeg2000FileMetadata metadata, Span<long> palette, Jpeg2000NativeRasterOutput output, CancellationToken token)
    {
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var layout = Jpeg2000Decoder.GetPlanarInformation(metadata.Codestream, planes, token);
        var samples = ArrayPool<int>.Shared.Rent(layout.SampleCount);
        try
        {
            _ = Jpeg2000Decoder.DecodePlanar(metadata.Codestream, samples, token);
            Write(Jpeg2000SampleRows.Create(metadata, layout, planes, samples, palette, token), output, in metadata, token);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(samples);
        }
    }

    /// <summary>Reconstructs wide native samples before display conversion.</summary>
    /// <param name="metadata">The codestream and channel mapping.</param>
    /// <param name="palette">Caller-owned storage for a native palette.</param>
    /// <param name="output">The colour transform and packed destination.</param>
    /// <param name="token">Cancels reconstruction and conversion.</param>
    private static void DecodeWide(Jpeg2000FileMetadata metadata, Span<long> palette, Jpeg2000NativeRasterOutput output, CancellationToken token)
    {
        Span<Jpeg2000ComponentPlane> planes = stackalloc Jpeg2000ComponentPlane[Jpeg2000Header.MaximumNativeComponents];
        var layout = Jpeg2000Decoder.GetWidePlanarInformation(metadata.Codestream, planes, token);
        var samples = ArrayPool<long>.Shared.Rent(layout.SampleCount);
        try
        {
            _ = Jpeg2000Decoder.DecodeWidePlanar(metadata.Codestream, samples, token);
            Write(Jpeg2000SampleRows.CreateWide(metadata, layout, planes, samples, palette, token), output, in metadata, token);
        }
        finally
        {
            ArrayPool<long>.Shared.Return(samples);
        }
    }

    /// <summary>Resolves the colour presentation and writes the final RGBA bytes.</summary>
    /// <param name="samples">The component reader on the output grid.</param>
    /// <param name="output">The channel routing, profile and packed destination.</param>
    /// <param name="metadata">The resolved file presentation and any native opacity key.</param>
    /// <param name="token">Cancels colour conversion.</param>
    private static void Write(Jpeg2000SampleRows samples, Jpeg2000NativeRasterOutput output, scoped in Jpeg2000FileMetadata metadata, CancellationToken token)
    {
        Span<Jpeg2000ComponentRegistration> registration = stackalloc Jpeg2000ComponentRegistration[Jpeg2000Header.MaximumNativeComponents];
        var rows = samples.WithRegistration(0, registration, token);
        WriteColors(rows, output, metadata.IsJpx, token);
        if (metadata.ChromaKeyValues != 0)
        {
            WriteChromaKey(rows, in metadata, output.Destination, token);
        }
    }

    /// <summary>Sets the packed alpha lane from matches in the original mapped channels.</summary>
    /// <param name="rows">The native rows on the same grid as the rendered colours.</param>
    /// <param name="metadata">The file containing the opacity key.</param>
    /// <param name="destination">The straight RGBA output.</param>
    /// <param name="token">Cancels applying the mask.</param>
    private static void WriteChromaKey(scoped Jpeg2000SampleRows rows, scoped in Jpeg2000FileMetadata metadata, Span<byte> destination, CancellationToken token)
    {
        const int Alpha = ImageSize.PixelBytes - 1;
        Span<long> storage = stackalloc long[byte.MaxValue];
        var key = storage[..metadata.ChromaKeyValues];
        metadata.CopyChromaKey(key, token);
        var rowBytes = rows.Size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < rows.Size.Height; row++)
        {
            token.ThrowIfCancellationRequested();
            Jpeg2000RowWriter.WriteKey(rows, row, key, destination.Slice(row * rowBytes, rowBytes)[Alpha..], ImageSize.PixelBytes, token);
        }
    }

    /// <summary>Renders the selected colour space and any explicit opacity plane.</summary>
    /// <param name="rows">The registered native rows.</param>
    /// <param name="output">The selected transform and packed destination.</param>
    /// <param name="jpx">Whether ICC samples use the JPX device range.</param>
    /// <param name="token">Cancels colour conversion.</param>
    private static void WriteColors(scoped Jpeg2000SampleRows rows, scoped Jpeg2000NativeRasterOutput output, bool jpx, CancellationToken token)
    {
        var channels = output.Channels;
        var destination = output.Destination;
        if (channels.ColorSpace is Jpeg2000ColorSpace.Sycc or Jpeg2000ColorSpace.ExtendedSycc)
        {
            Jpeg2000LumaChromaRaster.Write(rows, channels, destination, token);
            return;
        }

        if (output.Profile.ChannelCount != 0)
        {
            Jpeg2000IccRaster.Write(rows, channels, output.Profile, jpx, destination, token);
            return;
        }

        if (output.Lookup.ChannelCount != 0)
        {
            Jpeg2000IccLookupRaster.Write(rows, channels, output.Lookup, output.DeviceChannels, destination, token);
            return;
        }

        if (channels.ColorSpace == Jpeg2000ColorSpace.CieLab)
        {
            WriteLab(rows, output, token);
            return;
        }

        if (channels.ColorSpace is Jpeg2000ColorSpace.ExtendedSrgb or Jpeg2000ColorSpace.RommRedGreenBlue)
        {
            Jpeg2000ExtendedRedGreenBlueRaster.Write(rows, channels, destination, token);
            return;
        }

        var rowBytes = rows.Size.Width * ImageSize.PixelBytes;
        for (var y = 0; y < rows.Size.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            WriteRow(rows, y, channels, destination.Slice(y * rowBytes, rowBytes), token);
        }
    }

    /// <summary>Projects the selected native Lab channels directly into packed RGBA.</summary>
    /// <param name="rows">The bound channel and palette sampling grids.</param>
    /// <param name="output">The selected Lab description and output raster.</param>
    /// <param name="token">Cancels raster conversion.</param>
    private static void WriteLab(scoped Jpeg2000SampleRows rows, scoped Jpeg2000NativeRasterOutput output, CancellationToken token)
    {
        var width = rows.Size.Width;
        var rowBytes = width * ImageSize.PixelBytes;
        var routing = output.Channels;
        var layout = output.Lab;
        for (var y = 0; y < rows.Size.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            var opacity = routing.Opacity == 0 ? default : rows.GetChannel(routing.Opacity - 1, y);
            var channels = new Jpeg2000LabRowChannels(rows.GetChannel(layout.Lightness, y), rows.GetChannel(layout.A, y), rows.GetChannel(layout.B, y), opacity);
            var row = output.Destination.Slice(y * rowBytes, rowBytes);
            Jpeg2000LabRows.Write(channels, layout, row, ImageSize.PixelBytes, routing.Premultiplied, token);
            WriteOpacity(opacity, routing.Opacity != 0, row, width, token);
        }
    }

    /// <summary>Writes the three colour lanes and the alpha lane directly into one packed row.</summary>
    /// <param name="rows">The native sample rows.</param>
    /// <param name="y">The selected output row.</param>
    /// <param name="channels">The logical channel routing.</param>
    /// <param name="destination">The exact RGBA row.</param>
    /// <param name="token">Cancels sample conversion.</param>
    private static void WriteRow(Jpeg2000SampleRows rows, int y, Jp2Channels channels, Span<byte> destination, CancellationToken token)
    {
        const int Blue = PackedRedGreenBlueSamples.PixelBytes - 1;
        var red = rows.GetChannel(channels.Red, y);
        if (channels.Opacity == 0 && channels.Red == channels.Green && channels.Red == channels.Blue && red.IsRegistered)
        {
            Jpeg2000RowWriter.WriteRegisteredGrayRedGreenBlueAlpha(red, destination, token);
            return;
        }

        var opacity = channels.Opacity == 0 ? default : rows.GetChannel(channels.Opacity - 1, y);
        WriteColour(red, opacity, channels.Premultiplied, destination, token);
        WriteColour(rows.GetChannel(channels.Green, y), opacity, channels.Premultiplied, destination[1..], token);
        WriteColour(rows.GetChannel(channels.Blue, y), opacity, channels.Premultiplied, destination[Blue..], token);
        WriteOpacity(opacity, channels.Opacity != 0, destination, rows.Size.Width, token);
    }

    /// <summary>Writes the original opacity lane or fills it with full opacity.</summary>
    /// <param name="opacity">The optional native opacity row.</param>
    /// <param name="present">Whether the file declares opacity.</param>
    /// <param name="destination">The output RGBA row.</param>
    /// <param name="width">The number of output pixels.</param>
    /// <param name="token">Cancels writing the opacity row.</param>
    private static void WriteOpacity(scoped Jpeg2000RowChannel opacity, bool present, Span<byte> destination, int width, CancellationToken token)
    {
        const int Alpha = ImageSize.PixelBytes - 1;
        if (present)
        {
            Jpeg2000RowWriter.WriteSingle(opacity, destination[Alpha..], ImageSize.PixelBytes, token);
        }
        else
        {
            for (var x = 0; x < width; x++)
            {
                Jpeg2000RowWriter.CheckCancellation(x, token);
                destination[(x * ImageSize.PixelBytes) + Alpha] = byte.MaxValue;
            }
        }
    }

    /// <summary>Writes one colour lane, recovering straight samples if necessary.</summary>
    /// <param name="colour">The selected colour row.</param>
    /// <param name="opacity">The opacity row used for unassociation.</param>
    /// <param name="premultiplied">Whether to undo associated opacity.</param>
    /// <param name="destination">The output starting at this colour lane.</param>
    /// <param name="token">Cancels sample conversion.</param>
    private static void WriteColour(Jpeg2000RowChannel colour, Jpeg2000RowChannel opacity, bool premultiplied, Span<byte> destination, CancellationToken token)
    {
        if (premultiplied)
        {
            Jpeg2000RowWriter.WriteStraight(colour, opacity, destination, ImageSize.PixelBytes, token);
        }
        else
        {
            Jpeg2000RowWriter.WriteSingle(colour, destination, ImageSize.PixelBytes, token);
        }
    }
}
