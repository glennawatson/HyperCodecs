// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The interpretation of a contiguous 8-bit grayscale or red-green-blue pixel.</summary>
/// <param name="ColorChannels">The number of grayscale or red-green-blue channels before alpha.</param>
/// <param name="Channels">Samples stored per pixel.</param>
/// <param name="InvertGray">Whether black is the maximum grayscale value.</param>
/// <param name="AssociatedAlpha">Whether the stored color must be unpremultiplied.</param>
internal readonly record struct TiffStreamSamples(int ColorChannels, int Channels, bool InvertGray, bool AssociatedAlpha)
{
    /// <summary>Black is zero.</summary>
    private const ulong BlackIsZero = 1;

    /// <summary>Three color channels are stored as red, green and blue.</summary>
    private const ulong RedGreenBlue = 2;

    /// <summary>An alpha sample stored without premultiplying the color.</summary>
    private const ulong StraightAlpha = 2;

    /// <summary>The number of channels before alpha in a red-green-blue image.</summary>
    private const int RedGreenBlueChannels = 3;

    /// <summary>Bits in one sample channel.</summary>
    private const ulong BitsPerByte = 8;

    /// <summary>Reads the per-pixel channel layout and requires unsigned 8-bit samples.</summary>
    /// <param name="directory">The first page's directory.</param>
    /// <param name="scratch">Space for an out-of-line field element.</param>
    /// <param name="cancellationToken">Cancels directory reads.</param>
    /// <returns>The sample layout.</returns>
    internal static async ValueTask<TiffStreamSamples> ReadAsync(
        TiffStreamDirectory directory,
        Memory<byte> scratch,
        CancellationToken cancellationToken)
    {
        var samples = ReadLayout(directory);
        await RequireEightBitAsync(directory, samples.Channels, scratch, cancellationToken).ConfigureAwait(false);
        return samples;
    }

    /// <summary>Checks that all color and alpha channels use unsigned 8-bit samples.</summary>
    /// <param name="directory">The selected directory.</param>
    /// <param name="channels">The number of declared channels.</param>
    /// <param name="scratch">Space for the numeric fields.</param>
    /// <param name="cancellationToken">Cancels metadata reads.</param>
    /// <returns>The pending validation.</returns>
    internal static async ValueTask RequireEightBitAsync(TiffStreamDirectory directory, int channels, Memory<byte> scratch, CancellationToken cancellationToken)
    {
        await RequireUniformAsync(directory, TiffStreamTag.BitsPerSample, channels, BitsPerByte, scratch, cancellationToken)
            .ConfigureAwait(false);
        if (directory.FindField(TiffStreamTag.SampleFormat).HasValue)
        {
            await RequireUniformAsync(directory, TiffStreamTag.SampleFormat, channels, 1, scratch, cancellationToken)
                .ConfigureAwait(false);
        }
    }

    /// <summary>Reads channel order, grayscale interpretation and alpha association.</summary>
    /// <param name="directory">The first page's directory.</param>
    /// <returns>The packed sample layout.</returns>
    /// <exception cref="NotSupportedException">The sample order or channel count is not supported for streaming.</exception>
    private static TiffStreamSamples ReadLayout(in TiffStreamDirectory directory)
    {
        var photo = directory.GetScalar(TiffStreamTag.Photometric, ulong.MaxValue);
        if (photo > RedGreenBlue || directory.GetScalar(TiffStreamTag.PlanarConfiguration, 1) != 1
            || directory.GetScalar(TiffStreamTag.FillOrder, 1) != 1)
        {
            throw new NotSupportedException("TIFF streaming supports only chunky grayscale or RGB with normal bit order.");
        }

        var colors = photo == RedGreenBlue ? RedGreenBlueChannels : 1;
        var channels = directory.GetScalar(TiffStreamTag.SamplesPerPixel, 1);
        var alpha = directory.GetScalar(TiffStreamTag.ExtraSamples, 0);
        var hasAlpha = alpha is 1 or StraightAlpha;
        if (channels != (ulong)(colors + (hasAlpha ? 1 : 0)) || alpha > StraightAlpha)
        {
            throw new NotSupportedException("TIFF streaming supports only grayscale or RGB with at most one declared alpha sample.");
        }

        return new(colors, (int)channels, photo < BlackIsZero, alpha == 1);
    }

    /// <summary>Checks that every sample channel uses the same declared value.</summary>
    /// <param name="directory">The first page's directory.</param>
    /// <param name="tag">The field to validate.</param>
    /// <param name="channels">The number of stored samples per pixel.</param>
    /// <param name="expected">The supported value.</param>
    /// <param name="scratch">Space for an out-of-line field element.</param>
    /// <param name="cancellationToken">Cancels directory reads.</param>
    /// <returns>The pending validation.</returns>
    /// <exception cref="NotSupportedException">The page uses another sample width or representation.</exception>
    private static async ValueTask RequireUniformAsync(
        TiffStreamDirectory directory,
        TiffStreamTag tag,
        int channels,
        ulong expected,
        Memory<byte> scratch,
        CancellationToken cancellationToken)
    {
        if (directory.FindField(tag) is not { } field || field.Entry.Count != (ulong)channels)
        {
            throw new NotSupportedException("TIFF streaming requires a uniform unsigned 8-bit sample layout.");
        }

        for (var index = 0; index < channels; index++)
        {
            if (await directory.ReadElementAsync(field, index, scratch, cancellationToken).ConfigureAwait(false) != expected)
            {
                throw new NotSupportedException("TIFF streaming requires a uniform unsigned 8-bit sample layout.");
            }
        }
    }
}
