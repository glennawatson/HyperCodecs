// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Decodes PDF DCTDecode streams without applying a PDF colour space or Decode array.</summary>
public static class JpegPdfImages
{
    /// <summary>The sample depth of a PDF DCTDecode stream.</summary>
    private const int BytePrecision = 8;

    /// <summary>The number of components in RGB and YCbCr images.</summary>
    private const int ThreeComponents = 3;

    /// <summary>The number of legacy components for which PDF specifies no colour transform.</summary>
    private const int TwoComponents = ThreeComponents - 1;

    /// <summary>The number of components in CMYK and YCbCrK images.</summary>
    private const int FourComponents = ThreeComponents + 1;

    /// <summary>The Adobe APP14 code for YCbCrK conversion.</summary>
    private const int AdobeLumaChromaBlack = 2;

    /// <summary>Reads the output dimensions and component count without decoding the image.</summary>
    /// <param name="source">The stream bytes after any enclosing PDF filters have been decoded.</param>
    /// <param name="cancellationToken">Cancels frame parsing.</param>
    /// <returns>The byte plane layout.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static JpegPdfInformation GetInformation(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        GetInformation(source, JpegPdfReadMode.Strict, cancellationToken);

    /// <summary>Reads the byte plane layout for the selected PDF JPEG read mode.</summary>
    /// <param name="source">The stream bytes after any enclosing PDF filters have been decoded.</param>
    /// <param name="mode">Whether to accept legacy frame layouts.</param>
    /// <param name="cancellationToken">Cancels frame parsing.</param>
    /// <returns>The byte plane layout.</returns>
    public static JpegPdfInformation GetInformation(ReadOnlySpan<byte> source, JpegPdfReadMode mode, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)mode, (uint)JpegPdfReadMode.Compatible);
        var header = ReadHeader(source, mode, cancellationToken);
        return new(header.Size, header.Components);
    }

    /// <summary>Writes contiguous component planes in frame order, with each plane stored in row-major order.</summary>
    /// <param name="source">The stream bytes after any enclosing PDF filters have been decoded.</param>
    /// <param name="destination">The caller's byte planes, separate from the input. Excess bytes are left unchanged.</param>
    /// <param name="colorTransform">The PDF colour transform before the caller applies its colour space or Decode array.</param>
    /// <param name="cancellationToken">Cancels entropy decoding, reconstruction and conversion.</param>
    /// <returns>The decoded byte plane layout.</returns>
    /// <exception cref="ArgumentException">The output planes overlap the encoded source.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The output is too short or the transform value is undefined.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static JpegPdfInformation Decode(ReadOnlySpan<byte> source, Span<byte> destination, JpegPdfColorTransform colorTransform, CancellationToken cancellationToken) =>
        Decode(source, destination, colorTransform, JpegPdfReadMode.Strict, cancellationToken);

    /// <summary>Writes contiguous eight-bit component planes, optionally accepting legacy or incomplete discrete cosine transform frames.</summary>
    /// <param name="source">The stream bytes after any enclosing PDF filters have been decoded.</param>
    /// <param name="destination">The caller's separate byte planes. Excess bytes are unchanged.</param>
    /// <param name="colorTransform">The transform to apply before interpreting the PDF colour space.</param>
    /// <param name="mode">Whether to accept legacy frame layouts and salvage incomplete Huffman scans.</param>
    /// <param name="cancellationToken">Cancels entropy decoding, reconstruction and conversion.</param>
    /// <returns>The decoded byte plane layout.</returns>
    /// <exception cref="ArgumentException">The output planes overlap the encoded source.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The output is too short or a mode or transform is undefined.</exception>
    public static JpegPdfInformation Decode(ReadOnlySpan<byte> source, Span<byte> destination, JpegPdfColorTransform colorTransform, JpegPdfReadMode mode, CancellationToken cancellationToken)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)mode, (uint)JpegPdfReadMode.Compatible);
        ArgumentOutOfRangeException.ThrowIfLessThan((int)colorTransform, (int)JpegPdfColorTransform.Automatic, nameof(colorTransform));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((int)colorTransform, (int)JpegPdfColorTransform.Convert, nameof(colorTransform));
        var header = ReadHeader(source, mode, cancellationToken);
        var information = new JpegPdfInformation(header.Size, header.Components);
        var length = information.ByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));
        var planes = destination[..length];
        if (source.Overlaps(planes))
        {
            throw new ArgumentException("The JPEG sample planes overlap the encoded stream.", nameof(destination));
        }

        var convert = UsesTransform(header, colorTransform, mode);
        JpegDiscreteCosineTransform.Decode(source, planes, header, [], mode == JpegPdfReadMode.Compatible, cancellationToken);
        if (convert)
        {
            JpegPixels.TransformPdfPlanes(planes, header.Size, header.Components == FourComponents, cancellationToken);
        }

        return information;
    }

    /// <summary>Applies marker, dictionary and default transform precedence (ISO 32000-2, 7.4.8, Table 13).</summary>
    /// <param name="header">The component count and Adobe marker value.</param>
    /// <param name="requested">The transform from the PDF dictionary.</param>
    /// <param name="mode">Whether unmarked RGB component identifiers may override the PDF default.</param>
    /// <returns>Whether the components require colour conversion.</returns>
    /// <exception cref="NotSupportedException">The marker uses an unknown transform for this component count.</exception>
    internal static bool UsesTransform(in JpegHeader header, JpegPdfColorTransform requested, JpegPdfReadMode mode) => header switch
    {
        { Components: <= TwoComponents } or { AdobeTransform: 0 } => false,
        { AdobeTransform: -1, Color: JpegColor.RedGreenBlue, HasJfif: false } when mode == JpegPdfReadMode.Compatible && requested == JpegPdfColorTransform.Automatic => false,
        { AdobeTransform: -1 } => requested == JpegPdfColorTransform.Convert || (requested == JpegPdfColorTransform.Automatic && header.Components == ThreeComponents),
        { Components: ThreeComponents, AdobeTransform: 1 } or { Components: FourComponents, AdobeTransform: AdobeLumaChromaBlack } => true,
        _ => throw new NotSupportedException("The Adobe transform does not match the JPEG components."),
    };

    /// <summary>Validates the frame procedure and applies the selected PDF sample layout rules.</summary>
    /// <param name="source">The encoded JPEG.</param>
    /// <param name="mode">Whether to accept legacy frame layouts.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The frame and its embedded transform, if present.</returns>
    /// <exception cref="NotSupportedException">The frame layout or process is outside this filter.</exception>
    private static JpegHeader ReadHeader(ReadOnlySpan<byte> source, JpegPdfReadMode mode, CancellationToken cancellationToken)
    {
        var header = JpegHeader.Read(source, sizeOnly: false, cancellationToken);
        if (header.Process == JpegMarker.StartOfFrame3)
        {
            throw new NotSupportedException("PDF DCTDecode does not accept predictive lossless JPEG frames.");
        }

        return mode == JpegPdfReadMode.Compatible || (header.Precision == BytePrecision && header.Components != TwoComponents)
            ? header
            : throw new NotSupportedException("PDF DCTDecode requires an eight-bit DCT frame with one, three or four components.");
    }
}
