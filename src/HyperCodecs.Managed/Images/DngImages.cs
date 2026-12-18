// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;
using HyperCodecs.Images.Dng;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Images;

/// <summary>Reads Digital Negative metadata and images, and writes unsigned raw sensor samples.</summary>
public static class DngImages
{
    /// <summary>The number of supported TIFF orientation codes.</summary>
    private const int OrientationCount = 8;

    /// <summary>The number of dimensions in a color filter repeat.</summary>
    private const int PatternDimensions = 2;

    /// <summary>The TIFF-EP color code for red.</summary>
    private const byte RedPlane = 0;

    /// <summary>The TIFF-EP color code for green.</summary>
    private const byte GreenPlane = 1;

    /// <summary>The TIFF-EP color code for blue.</summary>
    private const byte BluePlane = 2;

    /// <summary>Gets the TIFF-EP plane colors used when CFAPlaneColor is absent.</summary>
    private static ReadOnlySpan<byte> DefaultPlaneColors => [RedPlane, GreenPlane, BluePlane];

    /// <summary>Checks whether the first TIFF directory has a Digital Negative version tag.</summary>
    /// <param name="source">The encoded file.</param>
    /// <param name="cancellationToken">Cancels format detection.</param>
    /// <returns>Whether the file identifies itself as Digital Negative.</returns>
    public static bool Matches(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TiffDirectoryReader.Matches(source))
        {
            return false;
        }

        try
        {
            var header = TiffDirectoryReader.ReadHeader(source);
            var root = new DngDirectory(source, header, header.FirstDirectoryOffset, cancellationToken);
            var version = root.Find(DngTags.Version);
            return version.Count == sizeof(uint) && version.Type == TiffFieldType.Byte && version.Data[0] != 0;
        }
        catch (InvalidDataException)
        {
            return false;
        }
    }

    /// <summary>Reads the camera identity, raw sample layout, color filter pattern and preview dimensions.</summary>
    /// <param name="source">The encoded Digital Negative.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The Digital Negative metadata.</returns>
    public static DngMetadata ReadMetadata(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var selection = DngSelection.Read(source, cancellationToken);
        var root = new DngDirectory(source, selection.Root, selection.Root.FirstDirectoryOffset, cancellationToken);
        var raw = new DngDirectory(source, selection.Root, selection.RawOffset, cancellationToken);
        var (current, backward) = selection.Versions;
        var layout = DngRaw.ReadLayout(raw, cancellationToken);
        var preview = selection.Preview.Offset == 0 ? (ImageSize?)null : selection.Preview.Size;
        var pattern = layout.IsColorFilterArray ? ReadPattern(raw, cancellationToken) : default;
        return new(
            ToVersion(current),
            ToVersion(backward),
            Encoding.ASCII.GetString(ReadCameraModel(root)),
            ReadOrientation(root),
            layout,
            preview,
            pattern.Size,
            pattern.Indices,
            pattern.PlaneColors);
    }

    /// <summary>Reads the original camera model bytes from the first Digital Negative directory.</summary>
    /// <param name="source">The encoded Digital Negative.</param>
    /// <param name="cancellationToken">Cancels reading the directory.</param>
    /// <returns>A slice of the source containing the camera model without its terminating null byte.</returns>
    /// <exception cref="InvalidDataException">The header or required camera model field is missing or malformed.</exception>
    public static ReadOnlySpan<byte> ReadUniqueCameraModel(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var header = TiffDirectoryReader.ReadHeader(source);
        var root = new DngDirectory(source, header, header.FirstDirectoryOffset, cancellationToken);
        _ = DngSelection.ReadVersion(root.Find(DngTags.Version));
        return ReadCameraModel(root);
    }

    /// <summary>Reads the full-resolution layout without decoding or processing sensor samples.</summary>
    /// <param name="source">The encoded Digital Negative.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The stored raw sample layout.</returns>
    public static DngRawLayout GetRawLayout(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var selection = DngSelection.Read(source, cancellationToken);
        var raw = new DngDirectory(source, selection.Root, selection.RawOffset, cancellationToken);
        return DngRaw.ReadLayout(raw, cancellationToken);
    }

    /// <summary>Writes unsigned sensor samples in stored row order, without camera processing.</summary>
    /// <param name="source">The encoded Digital Negative.</param>
    /// <param name="destination">The interleaved sample buffer, including masked sensor borders.</param>
    /// <param name="cancellationToken">Cancels directory discovery and sample decoding.</param>
    /// <returns>The stored layout of the decoded raw samples.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short for the raw samples.</exception>
    /// <exception cref="NotSupportedException">The raw sample format or compression is not supported.</exception>
    public static DngRawLayout DecodeRaw(ReadOnlySpan<byte> source, Span<uint> destination, CancellationToken cancellationToken)
    {
        var selection = DngSelection.Read(source, cancellationToken);
        var raw = new DngDirectory(source, selection.Root, selection.RawOffset, cancellationToken);
        var layout = DngRaw.ReadLayout(raw, cancellationToken);
        DngRaw.Decode(raw, layout, destination, cancellationToken);
        return layout;
    }

    /// <summary>Reads the dimensions of the largest primary rendered preview.</summary>
    /// <param name="source">The encoded Digital Negative.</param>
    /// <param name="cancellationToken">Cancels directory discovery.</param>
    /// <returns>The preview dimensions, or null when the file has no rendered preview.</returns>
    public static ImageSize? GetPreviewSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken)
    {
        var selection = DngSelection.Read(source, cancellationToken);
        return selection.Preview.Offset == 0 ? null : selection.Preview.Size;
    }

    /// <summary>Writes the largest primary rendered preview as packed RGBA8, without applying orientation.</summary>
    /// <param name="source">The encoded Digital Negative.</param>
    /// <param name="destination">The output buffer, at least four bytes per preview pixel.</param>
    /// <param name="cancellationToken">Cancels directory discovery and preview decoding.</param>
    /// <returns>The preview dimensions in stored order.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short for the preview.</exception>
    /// <exception cref="NotSupportedException">The file has no supported primary preview.</exception>
    public static ImageSize DecodePreview(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var selection = DngSelection.Read(source.Span, cancellationToken);
        if (selection.Preview.Offset == 0)
        {
            throw new NotSupportedException("The Digital Negative has no primary preview.");
        }

        var size = selection.Preview.Size;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, size.RedGreenBlueAlphaByteCount, nameof(destination));

        DngPreview.Decode(source, selection, destination, cancellationToken);
        return size;
    }

    /// <summary>Appends an uncompressed DNG with one unsigned sensor sample per Bayer-filtered pixel.</summary>
    /// <param name="samples">The row-major sensor codes with masked borders removed.</param>
    /// <param name="options">The sample dimensions, precision and camera calibration.</param>
    /// <param name="pattern">The filter repeat starting at the top-left sample.</param>
    /// <param name="destination">The output writer, which may contain partial output if canceled during writing.</param>
    /// <param name="cancellationToken">Cancels validation and encoding.</param>
    /// <exception cref="ArgumentNullException">The options or destination are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The precision, dimensions, pattern, levels or sample values are invalid.</exception>
    /// <exception cref="ArgumentException">The camera model or matrix calibration is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeBayerRaw(
        ReadOnlySpan<ushort> samples,
        DngRawEncodingOptions options,
        DngBayerPattern pattern,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        DngRawWriter.Encode(samples, options, 1, DngRawWriter.GetPattern(pattern), destination, cancellationToken);

    /// <summary>Appends an uncompressed DNG with interleaved linear camera red-green-blue sensor samples.</summary>
    /// <param name="samples">Red, green and blue codes for each pixel in row order, without masked borders or an alpha plane.</param>
    /// <param name="options">The sample dimensions, precision and camera calibration.</param>
    /// <param name="destination">The output writer, which may contain partial output if canceled during writing.</param>
    /// <param name="cancellationToken">Cancels validation and encoding.</param>
    /// <exception cref="ArgumentNullException">The options or destination are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The precision, dimensions, levels or sample values are invalid.</exception>
    /// <exception cref="ArgumentException">The camera model or matrix calibration is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void EncodeLinearRawRedGreenBlue(
        ReadOnlySpan<ushort> samples,
        DngRawEncodingOptions options,
        IBufferWriter<byte> destination,
        CancellationToken cancellationToken) =>
        DngRawWriter.Encode(samples, options, DngRawWriter.RedGreenBlueChannels, 0, destination, cancellationToken);

    /// <summary>Converts packed specification version octets to a public version.</summary>
    /// <param name="version">The four DNG version bytes with the major version in the high byte.</param>
    /// <returns>The specification version with all four components.</returns>
    private static Version ToVersion(uint version)
    {
        const int MinorShift = DngRaw.ByteBits * sizeof(ushort);
        const int MajorShift = MinorShift + DngRaw.ByteBits;
        return new((int)(version >> MajorShift), (byte)(version >> MinorShift), (byte)(version >> DngRaw.ByteBits), (byte)version);
    }

    /// <summary>Reads the required non-localized ASCII camera identifier.</summary>
    /// <param name="root">The TIFF root directory.</param>
    /// <returns>The model bytes without the null terminator.</returns>
    /// <exception cref="InvalidDataException">The required camera identifier is missing or malformed.</exception>
    private static ReadOnlySpan<byte> ReadCameraModel(DngDirectory root)
    {
        var field = root.Find(DngTags.UniqueCameraModel);
        if (field.Type != TiffFieldType.Ascii || field.Count <= 1 || field.Data[^1] != 0)
        {
            throw new InvalidDataException("Missing or invalid Digital Negative camera model.");
        }

        return field.Data[..^1];
    }

    /// <summary>Reads the TIFF orientation code without rotating the stored images.</summary>
    /// <param name="root">The TIFF root directory.</param>
    /// <returns>The orientation code, with 1 indicating the untransformed image.</returns>
    /// <exception cref="InvalidDataException">The orientation code is outside the TIFF range.</exception>
    private static int ReadOrientation(DngDirectory root)
    {
        var orientation = root.ReadScalar(DngTags.Orientation, 1);
        return orientation is > 0 and <= OrientationCount
            ? (int)orientation
            : throw new InvalidDataException("Invalid Digital Negative orientation code.");
    }

    /// <summary>Reads the repeating color plane indices and their TIFF-EP colors.</summary>
    /// <param name="raw">The directory holding the color filter array tags.</param>
    /// <param name="cancellationToken">Cancels validation of the color filter indices.</param>
    /// <returns>The repeat dimensions and a copy of the color plane map.</returns>
    /// <exception cref="InvalidDataException">The dimensions, plane indices or color codes are invalid.</exception>
    private static DngColorFilterPattern ReadPattern(DngDirectory raw, CancellationToken cancellationToken)
    {
        var repeats = raw.Find(DngTags.ColorFilterArrayRepeatPatternDimension);
        if (repeats.Type != TiffFieldType.Short || repeats.Count != PatternDimensions)
        {
            throw new InvalidDataException("Missing Digital Negative color filter dimensions.");
        }

        var size = new ImageSize((int)repeats.ReadUnsigned(1), (int)repeats.ReadUnsigned(0));
        var indices = raw.Find(DngTags.ColorFilterArrayPattern);
        if (indices.Type != TiffFieldType.Byte || size.Width == 0 || size.Height == 0 || indices.Count != (long)size.Width * size.Height)
        {
            throw new InvalidDataException("Invalid Digital Negative color filter pattern.");
        }

        var palette = raw.Find(DngTags.ColorFilterArrayPlaneColor);
        var planeColors = palette.Count == 0 ? DefaultPlaneColors : palette.Data;
        ValidatePlaneColors(indices.Data, planeColors, palette, cancellationToken);
        return new(size, indices.Data.ToArray(), planeColors.ToArray());
    }

    /// <summary>Checks whether each pattern index names one of the listed color planes.</summary>
    /// <param name="indices">The plane indices in one repeat of the filter pattern.</param>
    /// <param name="planeColors">The decoded codes, using TIFF-EP defaults if no palette field is present.</param>
    /// <param name="palette">The original optional palette field.</param>
    /// <param name="cancellationToken">Cancels validation of the indices.</param>
    /// <exception cref="InvalidDataException">The field type is not byte or an index refers to a missing color plane.</exception>
    private static void ValidatePlaneColors(ReadOnlySpan<byte> indices, ReadOnlySpan<byte> planeColors, DngField palette, CancellationToken cancellationToken)
    {
        if (palette.Count != 0 && palette.Type != TiffFieldType.Byte)
        {
            throw new InvalidDataException("Invalid type for Digital Negative color plane codes.");
        }

        foreach (var index in indices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (index >= planeColors.Length)
            {
                throw new InvalidDataException("The Digital Negative color filter pattern references an absent color plane.");
            }
        }
    }
}
