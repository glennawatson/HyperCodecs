// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Fits;

/// <summary>Applies FITS equation 3 to arrays in any supported storage type.</summary>
internal static class FitsPhysicalSamples
{
    /// <summary>The count of samples staged for a bulk conversion.</summary>
    internal const int BatchSamples = 256;

    /// <summary>Writes calibrated samples to the caller's destination.</summary>
    /// <param name="source">The FITS big-endian samples.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="information">The storage type and calibration.</param>
    /// <param name="cancellationToken">Cancels sample processing.</param>
    internal static void Read(ReadOnlySpan<byte> source, Span<double> destination, in FitsImageInformation information, CancellationToken cancellationToken)
    {
        var type = information.SampleType;
        if (type == FitsSampleType.UnsignedByte)
        {
            ReadSamples<byte>(source, destination, information, cancellationToken);
        }
        else if (type == FitsSampleType.Int16)
        {
            ReadSamples<short>(source, destination, information, cancellationToken);
        }
        else if (type == FitsSampleType.Int32)
        {
            ReadSamples<int>(source, destination, information, cancellationToken);
        }
        else if (type == FitsSampleType.Int64)
        {
            ReadSamples<long>(source, destination, information, cancellationToken);
        }
        else if (type == FitsSampleType.Single)
        {
            ReadSamples<float>(source, destination, information, cancellationToken);
        }
        else
        {
            ReadSamples<double>(source, destination, information, cancellationToken);
        }
    }

    /// <summary>Processes a batch at a time, staging only those samples needing a byte swap.</summary>
    /// <typeparam name="T">The exact managed sample type.</typeparam>
    /// <param name="source">The FITS big-endian samples.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="information">The storage type and calibration.</param>
    /// <param name="cancellationToken">Cancels processing between batches.</param>
    private static void ReadSamples<T>(ReadOnlySpan<byte> source, Span<double> destination, in FitsImageInformation information, CancellationToken cancellationToken)
        where T : unmanaged, INumberBase<T>
    {
        var width = FitsSampleStorage.Width(information.SampleType);
        var convertByteOrder = width > 1;
        Span<T> scratch = stackalloc T[BatchSamples];
        while (!destination.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(destination.Length, BatchSamples);
            var bytes = source[..(count * width)];
            if (convertByteOrder)
            {
                var samples = scratch[..count];
                FitsSampleStorage.Copy(bytes, MemoryMarshal.AsBytes(samples), width);
                Calibrate(samples, destination[..count], information.Scaling);
            }
            else
            {
                Calibrate(MemoryMarshal.Cast<byte, T>(bytes), destination[..count], information.Scaling);
            }

            source = source[bytes.Length..];
            destination = destination[count..];
        }
    }

    /// <summary>Tests BLANK before converting to double so exact integer comparisons survive.</summary>
    /// <typeparam name="T">The exact managed sample type.</typeparam>
    /// <param name="source">A group of native samples.</param>
    /// <param name="destination">The exact output span.</param>
    /// <param name="scaling">The header calibration.</param>
    private static void Calibrate<T>(ReadOnlySpan<T> source, Span<double> destination, in FitsScaling scaling)
        where T : unmanaged, INumberBase<T>
    {
        if (scaling.Blank is { } blank)
        {
            var marker = T.CreateChecked(blank);
            for (var index = 0; index < source.Length; index++)
            {
                var sample = source[index];
                destination[index] = sample == marker ? double.NaN : scaling.Zero + (scaling.Scale * double.CreateChecked(sample));
            }

            return;
        }

        if (scaling.Scale is 1 && scaling.Zero is 0)
        {
            for (var index = 0; index < source.Length; index++)
            {
                destination[index] = double.CreateChecked(source[index]);
            }

            return;
        }

        for (var index = 0; index < source.Length; index++)
        {
            destination[index] = scaling.Zero + (scaling.Scale * double.CreateChecked(source[index]));
        }
    }
}
