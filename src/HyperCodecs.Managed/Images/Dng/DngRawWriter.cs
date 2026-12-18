// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Numerics;

namespace HyperCodecs.Images.Dng;

/// <summary>Validates and writes uncompressed camera samples as a Digital Negative.</summary>
internal static class DngRawWriter
{
    /// <summary>The number of samples in a LinearRaw red-green-blue pixel.</summary>
    internal const ushort RedGreenBlueChannels = 3;

    /// <summary>The largest sensor value precision that fits a ushort.</summary>
    internal const int WordBits = DngRaw.ByteBits * sizeof(ushort);

    /// <summary>The default uncompressed strip target from TIFF 6.0 section 7.</summary>
    private const int TargetStripBytes = 8_192;

    /// <summary>The number of TIFF orientation codes.</summary>
    private const int MaximumOrientation = 8;

    /// <summary>The lowest printable ASCII code permitted in the camera name.</summary>
    private const char FirstPrintable = ' ';

    /// <summary>The highest printable ASCII code permitted in the camera name.</summary>
    private const char LastPrintable = '~';

    /// <summary>Writes a checked raw image without staging the image or seeking the output writer.</summary>
    /// <param name="samples">The exact row-major unsigned raw codes.</param>
    /// <param name="options">The sensor layout and color calibration.</param>
    /// <param name="channels">One sample for each Bayer pixel or three for LinearRaw red-green-blue.</param>
    /// <param name="pattern">The four packed Bayer plane indices, or zero for linear red-green-blue.</param>
    /// <param name="destination">The output writer.</param>
    /// <param name="cancellationToken">Cancels input validation, metadata and raw sample output.</param>
    internal static void Encode(
        ReadOnlySpan<ushort> samples,
        DngRawEncodingOptions options,
        ushort channels,
        uint pattern,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();

        var layout = GetLayout(samples.Length, options, channels, cancellationToken);
        Span<DngSignedRational> matrix = stackalloc DngSignedRational[DngWriteLayout.ColorMatrixCount];
        ReadMatrix(options.ColorMatrix1.Span, matrix);
        ValidateSamples(samples, (ushort)((1U << options.BitsPerSample) - 1), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        DngWriteDirectory.Write(destination, in layout, options, matrix, pattern, cancellationToken);
        DngRawPacking.Write(samples, layout.Strips, options.BitsPerSample, destination, cancellationToken);
    }

    /// <summary>Packs Bayer plane indices into one TIFF value slot in row order.</summary>
    /// <param name="pattern">The Bayer repeat at the origin of the active image.</param>
    /// <returns>A 32-bit little-endian value containing the four indices.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The pattern is not a supported Bayer repeat.</exception>
    internal static uint GetPattern(DngBayerPattern pattern) => pattern switch
    {
        DngBayerPattern.Rggb => 0x02010100,
        DngBayerPattern.Bggr => 0x00010102,
        DngBayerPattern.Grbg => 0x01020001,
        DngBayerPattern.Gbrg => 0x01000201,
        _ => throw new ArgumentOutOfRangeException(nameof(pattern), pattern, "Unknown DNG Bayer repeat."),
    };

    /// <summary>Checks TIFF field ranges and computes the file-relative strip offsets.</summary>
    /// <param name="sampleCount">The number of provided sensor samples.</param>
    /// <param name="options">The sensor layout and calibration.</param>
    /// <param name="channels">The number of stored samples per pixel.</param>
    /// <param name="cancellationToken">Cancels validation of the camera identifier.</param>
    /// <returns>The complete layout of the header, directory and strips.</returns>
    private static DngWriteLayout GetLayout(int sampleCount, DngRawEncodingOptions options, ushort channels, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(options.BitsPerSample, DngRaw.ByteBits);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.BitsPerSample, WordBits);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Size.Width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Size.Height);
        var rowSamples = (long)options.Size.Width * channels;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rowSamples, (long)int.MaxValue);
        ArgumentOutOfRangeException.ThrowIfNotEqual(rowSamples * options.Size.Height, (long)sampleCount, "samples");
        var rowBytes = ((rowSamples * options.BitsPerSample) + DngRaw.ByteBits - 1) / DngRaw.ByteBits;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rowBytes, (long)int.MaxValue);
        var stripRows = Math.Clamp(TargetStripBytes / (int)rowBytes, 1, options.Size.Height);
        ValidateCalibration(options, cancellationToken);
        var layout = new DngWriteLayout(
            new((int)rowSamples, (int)rowBytes, stripRows, options.Size.Height),
            channels,
            options.UniqueCameraModel.Length + 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(layout.PixelOffset + layout.Strips.TotalBytes, (long)uint.MaxValue);
        return layout;
    }

    /// <summary>Checks the raw level codes, orientation, illuminant and ASCII model name.</summary>
    /// <param name="options">The metadata to serialize into the TIFF directory.</param>
    /// <param name="cancellationToken">Cancels validation of the camera identifier.</param>
    /// <exception cref="ArgumentException">The camera model contains a non-printable character or the illuminant is unknown to this writer.</exception>
    private static void ValidateCalibration(DngRawEncodingOptions options, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.Orientation);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(options.Orientation, MaximumOrientation);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.WhiteLevel, options.BlackLevel);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)options.WhiteLevel, (1U << options.BitsPerSample) - 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(options.UniqueCameraModel);
        ArgumentOutOfRangeException.ThrowIfEqual(options.UniqueCameraModel.Length, int.MaxValue);
        if (options.CalibrationIlluminant is not
            (DngCalibrationIlluminant.Unknown or DngCalibrationIlluminant.Daylight or DngCalibrationIlluminant.Tungsten
            or >= DngCalibrationIlluminant.StandardLightA and <= DngCalibrationIlluminant.D50))
        {
            throw new ArgumentException("The DNG calibration illuminant is not supported.", nameof(options));
        }

        ValidateCameraModel(options, cancellationToken);
    }

    /// <summary>Checks camera model code units in bounded ASCII blocks.</summary>
    /// <param name="options">The encoder options with a nonblank camera model.</param>
    /// <param name="cancellationToken">Cancels validation between blocks.</param>
    /// <exception cref="ArgumentException">The model contains a non-printable code unit.</exception>
    private static void ValidateCameraModel(DngRawEncodingOptions options, CancellationToken cancellationToken)
    {
        const int BlockCharacters = 4_096;
        var characters = options.UniqueCameraModel.AsSpan();
        while (!characters.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(characters.Length, BlockCharacters);
            if (characters[..count].ContainsAnyExceptInRange(FirstPrintable, LastPrintable))
            {
                throw new ArgumentException("The DNG camera model must be printable ASCII.", nameof(options));
            }

            characters = characters[count..];
        }
    }

    /// <summary>Copies and validates the camera calibration before any output can be written.</summary>
    /// <param name="source">The nine signed rational coefficients supplied by the caller.</param>
    /// <param name="matrix">Scratch storage holding the validated coefficients.</param>
    private static void ReadMatrix(ReadOnlySpan<DngSignedRational> source, Span<DngSignedRational> matrix)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(source.Length, matrix.Length, nameof(DngRawEncodingOptions.ColorMatrix1));
        source.CopyTo(matrix);
        Span<double> coefficients = stackalloc double[DngWriteLayout.ColorMatrixCount];
        for (var index = 0; index < matrix.Length; index++)
        {
            var (numerator, denominator) = matrix[index];
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(denominator, nameof(DngRawEncodingOptions.ColorMatrix1));
            coefficients[index] = (double)numerator / denominator;
        }

        ArgumentOutOfRangeException.ThrowIfEqual(Determinant(coefficients), 0.0, nameof(DngRawEncodingOptions.ColorMatrix1));
    }

    /// <summary>Checks whether the color calibration can be inverted from camera red-green-blue to XYZ.</summary>
    /// <param name="matrix">The three matrix rows in consecutive order.</param>
    /// <returns>The determinant of the calibration matrix.</returns>
    private static double Determinant(ReadOnlySpan<double> matrix)
    {
        var first = matrix[..RedGreenBlueChannels];
        var second = matrix.Slice(RedGreenBlueChannels, RedGreenBlueChannels);
        var third = matrix[(RedGreenBlueChannels + RedGreenBlueChannels)..];
        const int Last = RedGreenBlueChannels - 1;
        return (first[0] * ((second[1] * third[Last]) - (second[Last] * third[1])))
            - (first[1] * ((second[0] * third[Last]) - (second[Last] * third[0])))
            + (first[Last] * ((second[0] * third[1]) - (second[1] * third[0])));
    }

    /// <summary>Rejects out-of-range sample codes before advancing the output writer.</summary>
    /// <param name="samples">The entire input image in stored sample order.</param>
    /// <param name="maximum">The largest code representable by the declared sample precision.</param>
    /// <param name="cancellationToken">Cancels validation of long images.</param>
    private static void ValidateSamples(ReadOnlySpan<ushort> samples, ushort maximum, CancellationToken cancellationToken)
    {
        if (maximum == ushort.MaxValue)
        {
            return;
        }

        while (!samples.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(samples.Length, TargetStripBytes);
            ValidateRange(samples[..count], maximum);
            samples = samples[count..];
        }
    }

    /// <summary>Checks a bounded block of codes using SIMD and a scalar tail.</summary>
    /// <param name="samples">The bounded sample block.</param>
    /// <param name="maximum">The greatest valid code.</param>
    private static void ValidateRange(ReadOnlySpan<ushort> samples, ushort maximum)
    {
        var index = 0;
        if (Vector.IsHardwareAccelerated)
        {
            var ceiling = new Vector<ushort>(maximum);
            var limit = samples.Length - Vector<ushort>.Count;
            for (; index <= limit; index += Vector<ushort>.Count)
            {
                var codes = new Vector<ushort>(samples[index..]);
                ArgumentOutOfRangeException.ThrowIfEqual(Vector.GreaterThanAny(codes, ceiling), true, nameof(samples));
            }
        }

        for (; index < samples.Length; index++)
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThan(samples[index], maximum, nameof(samples));
        }
    }
}
