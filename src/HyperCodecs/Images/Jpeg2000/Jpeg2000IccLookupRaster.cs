// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Icc;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Converts native JPX channels through an ICC device lookup into straight RGBA.</summary>
internal static class Jpeg2000IccLookupRaster
{
    /// <summary>The pixels gathered together from planar device samples.</summary>
    private const int BatchWidth = 32;

    /// <summary>The index of opacity in an RGBA pixel.</summary>
    private const int AlphaIndex = ImageSize.PixelBytes - 1;

    /// <summary>Converts each device sample at its original precision with optional image-wide opacity.</summary>
    /// <param name="samples">The mapped channels and native sample grids.</param>
    /// <param name="channels">The opacity association.</param>
    /// <param name="lookup">The validated device-to-PCS lookup.</param>
    /// <param name="deviceChannels">The logical channels in profile order.</param>
    /// <param name="destination">The exact RGBA raster.</param>
    /// <param name="token">Cancels conversion.</param>
    internal static void Write(
        scoped Jpeg2000SampleRows samples,
        Jp2Channels channels,
        IccLookupTransform lookup,
        ReadOnlySpan<byte> deviceChannels,
        Span<byte> destination,
        CancellationToken token)
    {
        Span<float> deviceSamples = stackalloc float[BatchWidth * IccLookupColorLookupTable.MaximumChannels];
        var width = samples.Size.Width;
        for (var row = 0; row < samples.Size.Height; row++)
        {
            var opacity = channels.Opacity == 0 ? default : samples.GetChannel(channels.Opacity - 1, row);
            for (var column = 0; column < width;)
            {
                token.ThrowIfCancellationRequested();
                var count = Math.Min(BatchWidth, width - column);
                var batch = deviceSamples[..(count * deviceChannels.Length)];
                Gather(samples, deviceChannels, row, column, batch);
                var byteCount = count * ImageSize.PixelBytes;
                WriteBatch(batch, opacity, channels.Premultiplied, lookup, column, destination[..byteCount], token);
                column += count;
                destination = destination[byteCount..];
            }
        }
    }

    /// <summary>Interleaves a short run of normalized samples without a separate device raster.</summary>
    /// <param name="samples">The mapped native planes.</param>
    /// <param name="deviceChannels">The logical channels in profile order.</param>
    /// <param name="row">The output row.</param>
    /// <param name="firstColumn">The first output column in the run.</param>
    /// <param name="batch">The interleaved device samples.</param>
    private static void Gather(scoped Jpeg2000SampleRows samples, ReadOnlySpan<byte> deviceChannels, int row, int firstColumn, Span<float> batch)
    {
        for (var deviceChannel = 0; deviceChannel < deviceChannels.Length; deviceChannel++)
        {
            var channel = samples.GetChannel(deviceChannels[deviceChannel], row);
            var column = firstColumn;
            for (var index = deviceChannel; index < batch.Length; index += deviceChannels.Length)
            {
                batch[index] = (float)Jpeg2000IccRaster.DeviceUnit(channel, column, jpx: true);
                column++;
            }
        }
    }

    /// <summary>Unassociates opacity in device space before applying the profile.</summary>
    /// <param name="batch">The normalized device samples.</param>
    /// <param name="opacity">The optional opacity channel.</param>
    /// <param name="premultiplied">Whether input colours include the opacity factor.</param>
    /// <param name="lookup">The selected ICC lookup.</param>
    /// <param name="column">The first output column in the run.</param>
    /// <param name="destination">The exact RGBA slice for the run.</param>
    /// <param name="token">Cancels lookup conversion.</param>
    private static void WriteBatch(
        Span<float> batch,
        scoped Jpeg2000RowChannel opacity,
        bool premultiplied,
        IccLookupTransform lookup,
        int column,
        Span<byte> destination,
        CancellationToken token)
    {
        const double Half = 0.5;
        var channelCount = lookup.ChannelCount;
        while (!destination.IsEmpty)
        {
            var alpha = opacity.Maximum == 0 ? 1.0 : opacity.Magnitude(column) / (double)opacity.Maximum;
            if (premultiplied && alpha == 0)
            {
                destination[..ImageSize.PixelBytes].Clear();
            }
            else
            {
                var pixel = batch[..channelCount];
                if (premultiplied)
                {
                    for (var channel = 0; channel < pixel.Length; channel++)
                    {
                        pixel[channel] = (float)Math.Min(1, pixel[channel] / alpha);
                    }
                }

                IccSrgb.WriteRedGreenBlue(lookup.ToXyz(pixel, token), destination);
                destination[AlphaIndex] = (byte)((alpha * byte.MaxValue) + Half);
            }

            batch = batch[channelCount..];
            destination = destination[ImageSize.PixelBytes..];
            column++;
        }
    }
}
