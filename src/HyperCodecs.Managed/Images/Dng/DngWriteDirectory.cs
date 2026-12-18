// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Text;
using HyperCodecs.Images.Tiff;
using static HyperCodecs.Images.Tiff.ClassicTiffFields;

namespace HyperCodecs.Images.Dng;

/// <summary>Writes the sorted classic TIFF directory and metadata values for a raw DNG.</summary>
internal static class DngWriteDirectory
{
    /// <summary>The byte value 1, 4, 0, 0, read as a little-endian word.</summary>
    private const uint WritingVersion = 0x00000401;

    /// <summary>The byte value 1, 0, 0, 0, read as a little-endian word.</summary>
    private const uint BackwardVersion = 0x00000001;

    /// <summary>The packed 2 by 2 repeat dimensions, in TIFF SHORT order.</summary>
    private const uint BayerRepeat = 0x00020002;

    /// <summary>The plane codes red, green, and blue in one little-endian value slot.</summary>
    private const uint RedGreenBluePlaneCodes = 0x00020100;

    /// <summary>The number of dimensions of a Bayer repeat.</summary>
    private const uint RepeatDimensions = 2;

    /// <summary>The tag for the zero-light raw code.</summary>
    private const ushort BlackLevel = 50_714;

    /// <summary>The tag for the saturation raw code.</summary>
    private const ushort WhiteLevel = 50_717;

    /// <summary>The tag for the signed XYZ-to-camera calibration matrix.</summary>
    private const ushort ColorMatrix1 = 50_721;

    /// <summary>The tag for the illuminant of the calibration matrix.</summary>
    private const ushort CalibrationIlluminant1 = 50_778;

    /// <summary>The number of metadata bytes requested from the writer in one chunk.</summary>
    private const int ChunkBytes = 8_192;

    /// <summary>Writes every non-pixel byte in file order.</summary>
    /// <param name="destination">The writer for the DNG file.</param>
    /// <param name="layout">The checked strip geometry and file offsets.</param>
    /// <param name="options">The sensor metadata to encode.</param>
    /// <param name="matrix">The checked XYZ-to-camera calibration coefficients.</param>
    /// <param name="pattern">The packed Bayer repeat, or zero for linear red-green-blue.</param>
    /// <param name="cancellationToken">Cancels bounded metadata writes.</param>
    internal static void Write(
        IBufferWriter<byte> destination,
        in DngWriteLayout layout,
        DngRawEncodingOptions options,
        ReadOnlySpan<DngSignedRational> matrix,
        uint pattern,
        CancellationToken cancellationToken)
    {
        var prefix = destination.GetSpan(layout.PrefixBytes)[..layout.PrefixBytes];
        prefix.Clear();
        "II*\0"u8.CopyTo(prefix);
        BinaryPrimitives.WriteUInt32LittleEndian(prefix[sizeof(uint)..], TiffDirectoryReader.ClassicHeaderSize);
        BinaryPrimitives.WriteUInt16LittleEndian(prefix[TiffDirectoryReader.ClassicHeaderSize..], layout.EntryCount);

        const int FirstEntry = TiffDirectoryReader.ClassicHeaderSize + sizeof(ushort);
        var tail = WriteBaseline(prefix[FirstEntry..], in layout, options);
        WriteDngFields(tail, in layout, options, pattern);
        WriteValues(prefix, in layout, options, matrix);
        destination.Advance(layout.PrefixBytes);

        if (!layout.HasInlineCamera)
        {
            WriteCamera(destination, options.UniqueCameraModel, cancellationToken);
        }

        if (layout.Strips.Count <= 1)
        {
            return;
        }

        WriteStripTable(destination, in layout, offsets: true, cancellationToken);
        WriteStripTable(destination, in layout, offsets: false, cancellationToken);
    }

    /// <summary>Writes the TIFF fields that describe the raw raster and strips.</summary>
    /// <param name="entries">The bytes starting at the first image file directory entry.</param>
    /// <param name="layout">The checked out-of-line field offsets.</param>
    /// <param name="options">The image dimensions, precision and orientation.</param>
    /// <returns>The bytes starting at the first DNG-specific field.</returns>
    private static Span<byte> WriteBaseline(Span<byte> entries, in DngWriteLayout layout, DngRawEncodingOptions options)
    {
        var strips = layout.Strips;
        var count = (uint)strips.Count;
        var offsets = (uint)(count == 1 ? layout.PixelOffset : layout.StripOffsets);
        var lengths = count == 1 ? (uint)strips.FullBytes : (uint)layout.StripLengths;
        var bits = layout.IsBayer ? (uint)options.BitsPerSample : (uint)layout.BitsOffset;
        var photometric = layout.IsBayer ? DngSelection.ColorFilterArray : DngSelection.LinearRaw;

        entries = WriteEntry(entries, DngTags.NewSubfileType, TiffFieldType.Long, 1, 0);
        entries = WriteEntry(entries, DngTags.Width, TiffFieldType.Long, 1, (uint)options.Size.Width);
        entries = WriteEntry(entries, DngTags.Height, TiffFieldType.Long, 1, (uint)options.Size.Height);
        entries = WriteEntry(entries, DngTags.BitsPerSample, TiffFieldType.Short, layout.Channels, bits);
        entries = WriteEntry(entries, DngTags.Compression, TiffFieldType.Short, 1, (uint)DngRaw.Uncompressed);
        entries = WriteEntry(entries, DngTags.Photometric, TiffFieldType.Short, 1, (uint)photometric);
        entries = WriteEntry(entries, DngTags.StripOffsets, TiffFieldType.Long, count, offsets);
        entries = WriteEntry(entries, DngTags.Orientation, TiffFieldType.Short, 1, (uint)options.Orientation);
        entries = WriteEntry(entries, DngTags.SamplesPerPixel, TiffFieldType.Short, 1, layout.Channels);
        entries = WriteEntry(entries, DngTags.RowsPerStrip, TiffFieldType.Long, 1, (uint)strips.RowsPerStrip);
        entries = WriteEntry(entries, DngTags.StripByteCounts, TiffFieldType.Long, count, lengths);
        entries = WriteEntry(entries, (ushort)TiffTag.XResolution, TiffFieldType.Rational, 1, (uint)layout.XResolutionOffset);
        entries = WriteEntry(entries, (ushort)TiffTag.YResolution, TiffFieldType.Rational, 1, (uint)layout.YResolutionOffset);
        entries = WriteEntry(entries, DngTags.PlanarConfiguration, TiffFieldType.Short, 1, 1);
        return WriteEntry(entries, (ushort)TiffTag.ResolutionUnit, TiffFieldType.Short, 1, 1);
    }

    /// <summary>Writes DNG version, camera, color and raw level tags in ascending order.</summary>
    /// <param name="entries">The bytes starting at the first DNG-specific tag.</param>
    /// <param name="layout">The checked field representation and offsets.</param>
    /// <param name="options">The camera identity, raw levels and calibration illuminant.</param>
    /// <param name="pattern">The Bayer repeat, used only for colour filter array images.</param>
    private static void WriteDngFields(Span<byte> entries, in DngWriteLayout layout, DngRawEncodingOptions options, uint pattern)
    {
        if (layout.IsBayer)
        {
            entries = WriteEntry(entries, DngTags.ColorFilterArrayRepeatPatternDimension, TiffFieldType.Short, RepeatDimensions, BayerRepeat);
            entries = WriteEntry(entries, DngTags.ColorFilterArrayPattern, TiffFieldType.Byte, sizeof(uint), pattern);
        }

        entries = WriteEntry(entries, DngTags.Version, TiffFieldType.Byte, sizeof(uint), WritingVersion);
        entries = WriteEntry(entries, DngTags.BackwardVersion, TiffFieldType.Byte, sizeof(uint), BackwardVersion);
        var camera = layout.HasInlineCamera ? InlineCamera(options.UniqueCameraModel) : (uint)layout.PrefixBytes;
        entries = WriteEntry(entries, DngTags.UniqueCameraModel, TiffFieldType.Ascii, (uint)layout.CameraBytes, camera);
        if (layout.IsBayer)
        {
            entries = WriteEntry(entries, DngTags.ColorFilterArrayPlaneColor, TiffFieldType.Byte, DngRawWriter.RedGreenBlueChannels, RedGreenBluePlaneCodes);
        }

        var black = layout.IsBayer ? options.BlackLevel : (uint)layout.BlackOffset;
        var white = layout.IsBayer ? options.WhiteLevel : (uint)layout.WhiteOffset;
        entries = WriteEntry(entries, BlackLevel, TiffFieldType.Short, layout.Channels, black);
        entries = WriteEntry(entries, WhiteLevel, TiffFieldType.Short, layout.Channels, white);
        entries = WriteEntry(entries, ColorMatrix1, TiffFieldType.SignedRational, DngWriteLayout.ColorMatrixCount, (uint)layout.MatrixOffset);
        _ = WriteEntry(entries, CalibrationIlluminant1, TiffFieldType.Short, 1, (uint)options.CalibrationIlluminant);
    }

    /// <summary>Writes the fixed out-of-line fields after the directory.</summary>
    /// <param name="prefix">The DNG prefix being constructed.</param>
    /// <param name="layout">The checked offsets of all values.</param>
    /// <param name="options">The stored sample precision and black and white levels.</param>
    /// <param name="matrix">The checked color calibration coefficients.</param>
    private static void WriteValues(Span<byte> prefix, in DngWriteLayout layout, DngRawEncodingOptions options, ReadOnlySpan<DngSignedRational> matrix)
    {
        if (!layout.IsBayer)
        {
            WriteChannels(prefix[layout.BitsOffset..], (ushort)options.BitsPerSample);
            WriteChannels(prefix[layout.BlackOffset..], options.BlackLevel);
            WriteChannels(prefix[layout.WhiteOffset..], options.WhiteLevel);
        }

        WriteRational(prefix[layout.XResolutionOffset..], 1, 1);
        WriteRational(prefix[layout.YResolutionOffset..], 1, 1);
        var values = prefix[layout.MatrixOffset..];
        foreach (var coefficient in matrix)
        {
            WriteRational(values, coefficient.Numerator, coefficient.Denominator);
            values = values[DngWriteLayout.RationalBytes..];
        }
    }

    /// <summary>Stores the same SHORT value for each of the three linear red-green-blue samples.</summary>
    /// <param name="output">The six output bytes in planar component order.</param>
    /// <param name="value">The common channel value.</param>
    private static void WriteChannels(Span<byte> output, ushort value)
    {
        for (var channel = 0; channel < DngRawWriter.RedGreenBlueChannels; channel++)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(output[(channel * sizeof(ushort))..], value);
        }
    }

    /// <summary>Writes the two 32-bit fields of a TIFF rational.</summary>
    /// <param name="output">The first byte of the TIFF value.</param>
    /// <param name="numerator">The signed or nonnegative numerator.</param>
    /// <param name="denominator">The positive denominator.</param>
    private static void WriteRational(Span<byte> output, int numerator, int denominator)
    {
        BinaryPrimitives.WriteInt32LittleEndian(output, numerator);
        BinaryPrimitives.WriteInt32LittleEndian(output[sizeof(int)..], denominator);
    }

    /// <summary>Packs a short ASCII camera identifier with its null byte into a TIFF entry.</summary>
    /// <param name="camera">At most three printable ASCII characters.</param>
    /// <returns>The little-endian value word.</returns>
    private static uint InlineCamera(string camera)
    {
        var value = 0U;
        for (var index = 0; index < camera.Length; index++)
        {
            value |= (uint)camera[index] << (index * DngRaw.ByteBits);
        }

        return value;
    }

    /// <summary>Appends an out-of-line ASCII camera identifier and keeps the next field word-aligned.</summary>
    /// <param name="destination">The output writer.</param>
    /// <param name="camera">The validated printable ASCII model.</param>
    /// <param name="cancellationToken">Cancels between output chunks.</param>
    private static void WriteCamera(IBufferWriter<byte> destination, string camera, CancellationToken cancellationToken)
    {
        var characters = camera.AsSpan();
        while (!characters.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(characters.Length, ChunkBytes);
            _ = Ascii.FromUtf16(characters[..count], destination.GetSpan(count), out _);
            destination.Advance(count);
            characters = characters[count..];
        }

        const int WordBytes = sizeof(ushort);
        var tail = WordBytes - (camera.Length & 1);
        destination.GetSpan(tail)[..tail].Clear();
        destination.Advance(tail);
    }

    /// <summary>Appends strip offsets or strip lengths in bounded chunks.</summary>
    /// <param name="destination">The output writer.</param>
    /// <param name="layout">The strip geometry and first strip location.</param>
    /// <param name="offsets">Whether to store file positions rather than encoded lengths.</param>
    /// <param name="cancellationToken">Cancels between chunks of table entries.</param>
    private static void WriteStripTable(IBufferWriter<byte> destination, in DngWriteLayout layout, bool offsets, CancellationToken cancellationToken)
    {
        var strips = layout.Strips;
        for (var first = 0; first < strips.Count;)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var count = Math.Min(strips.Count - first, ChunkBytes / sizeof(uint));
            var output = destination.GetSpan(count * sizeof(uint));
            for (var index = 0; index < count; index++)
            {
                var strip = first + index;
                var value = offsets ? (uint)(layout.PixelOffset + ((long)strip * strips.FullBytes)) : strips.GetLength(strip);
                BinaryPrimitives.WriteUInt32LittleEndian(output[(index * sizeof(uint))..], value);
            }

            destination.Advance(count * sizeof(uint));
            first += count;
        }
    }
}
