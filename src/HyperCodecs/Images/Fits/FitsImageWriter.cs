// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Fits;

/// <summary>Writes FITS arrays and their zero-filled logical block tails.</summary>
internal static class FitsImageWriter
{
    /// <summary>Encodes opaque grayscale pixels as an unscaled FITS primary array.</summary>
    /// <param name="redGreenBlueAlpha">The packed RGBA8 raster.</param>
    /// <param name="size">The image dimensions.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="cancellationToken">Cancels writing and pixel validation.</param>
    internal static void WriteGrayscale(ReadOnlySpan<byte> redGreenBlueAlpha, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentOutOfRangeException.ThrowIfNotEqual(redGreenBlueAlpha.Length, size.RedGreenBlueAlphaByteCount, nameof(redGreenBlueAlpha));
        FitsGrayscalePixels.Validate(redGreenBlueAlpha, cancellationToken);

        ReadOnlySpan<int> axes = [size.Width, size.Height];
        FitsHeaderWriter.Write(destination, axes, FitsSampleType.UnsignedByte, FitsScaling.Identity, false, cancellationToken);

        var dataLength = redGreenBlueAlpha.Length / ImageSize.PixelBytes;
        while (!redGreenBlueAlpha.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(redGreenBlueAlpha.Length, FitsSampleStorage.BatchBytes);
            var bytes = count / ImageSize.PixelBytes;
            FitsGrayscalePixels.Pack(redGreenBlueAlpha[..count], destination.GetSpan(bytes)[..bytes]);
            destination.Advance(bytes);
            redGreenBlueAlpha = redGreenBlueAlpha[count..];
        }

        WritePadding(destination, dataLength, cancellationToken);
    }

    /// <summary>Writes the native sample bits as a primary array or IMAGE extension.</summary>
    /// <typeparam name="T">The exact managed sample type.</typeparam>
    /// <param name="samples">The complete native array, in FITS axis order.</param>
    /// <param name="axes">The nonnegative dimension sizes.</param>
    /// <param name="scaling">The calibration metadata.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="extension">Whether to write the IMAGE variant.</param>
    /// <param name="cancellationToken">Cancels writing.</param>
    internal static void WriteSamples<T>(
        ReadOnlySpan<T> samples,
        ReadOnlySpan<int> axes,
        in FitsScaling scaling,
        IBufferWriter<byte> destination,
        bool extension,
        CancellationToken cancellationToken)
        where T : unmanaged
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(destination);
        var type = FitsSampleStorage.Of<T>();
        ValidateShape(axes, samples.Length);
        ValidateCalibration(type, scaling);

        var bytes = MemoryMarshal.AsBytes(samples);
        FitsHeaderWriter.Write(destination, axes, type, scaling, extension, cancellationToken);
        WriteData(bytes, FitsSampleStorage.Width(type), destination, cancellationToken);
        WritePadding(destination, bytes.Length, cancellationToken);
    }

    /// <summary>Verifies the array counts before any output is written.</summary>
    /// <param name="axes">The requested dimension sizes.</param>
    /// <param name="sampleCount">The length of the caller's sample span.</param>
    internal static void ValidateShape(ReadOnlySpan<int> axes, int sampleCount)
    {
        const long ProductLimit = (long)int.MaxValue + 1;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(axes.Length, FitsFraming.MaximumAxes, nameof(axes));
        long product = axes.IsEmpty ? 0 : 1;
        foreach (var axis in axes)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(axis, nameof(axes));
            product = Math.Min(product * axis, ProductLimit);
        }

        ArgumentOutOfRangeException.ThrowIfNotEqual(product, (long)sampleCount, nameof(sampleCount));
    }

    /// <summary>Validates the numeric metadata against the FITS sample type.</summary>
    /// <param name="type">The exact stored sample type.</param>
    /// <param name="scaling">The image calibration.</param>
    /// <exception cref="ArgumentOutOfRangeException">The calibration is non-finite or the undefined sample marker does not fit the sample type.</exception>
    internal static void ValidateCalibration(FitsSampleType type, in FitsScaling scaling)
    {
        if (!double.IsFinite(scaling.Scale) || !double.IsFinite(scaling.Zero))
        {
            throw new ArgumentOutOfRangeException(nameof(scaling), "FITS BSCALE and BZERO must be finite.");
        }

        if (scaling.Blank is { } blank && !FitsSampleStorage.AllowsBlank(type, blank))
        {
            throw new ArgumentOutOfRangeException(nameof(scaling), "FITS BLANK must fit a stored integer.");
        }
    }

    /// <summary>Fills the last partial data block with zero bytes.</summary>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="dataBytes">The count of unpadded data bytes.</param>
    /// <param name="cancellationToken">Cancels the padding write.</param>
    internal static void WritePadding(IBufferWriter<byte> destination, int dataBytes, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var length = (int)(FitsFraming.Padded(dataBytes) - dataBytes);
        if (length == 0)
        {
            return;
        }

        destination.GetSpan(length)[..length].Clear();
        destination.Advance(length);
    }

    /// <summary>Emits the data blocks in FITS big-endian order.</summary>
    /// <param name="data">The exact native sample bits.</param>
    /// <param name="width">The width of one stored sample in bytes.</param>
    /// <param name="destination">The output buffer writer.</param>
    /// <param name="cancellationToken">Cancels processing between chunks.</param>
    private static void WriteData(ReadOnlySpan<byte> data, int width, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!data.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(data.Length, FitsSampleStorage.BatchBytes);
            FitsSampleStorage.Copy(data[..count], destination.GetSpan(count)[..count], width);
            destination.Advance(count);
            data = data[count..];
        }
    }
}
