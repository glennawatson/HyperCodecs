// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Runtime.Intrinsics;
using System.Text.Unicode;

namespace HyperCodecs.Images.Eps;

/// <summary>Writes single-page EPSF 3.0 artwork as a Level 2 RGB image.</summary>
internal static class EpsEncoder
{
    /// <summary>The room reserved for the header and PostScript image dictionary.</summary>
    private const int HeaderCapacity = 512;

    /// <summary>The number of whole pixels on each complete hex line.</summary>
    private const int PixelsPerLine = 32;

    /// <summary>The number of RGB samples in each output pixel.</summary>
    private const int RedGreenBlueBytesPerPixel = ImageSize.PixelBytes - 1;

    /// <summary>The source RGBA bytes consumed by one complete hex line.</summary>
    private const int SourceBytesPerLine = PixelsPerLine * ImageSize.PixelBytes;

    /// <summary>The number of ASCII hexadecimal digits in one sample byte.</summary>
    private const int DigitsPerByte = 2;

    /// <summary>The executed data-source call and the filter terminator occupy one line each.</summary>
    private const int NonSampleLines = 2;

    /// <summary>Appends an RGB EPS with one point per pixel, dropping alpha without changing RGB values.</summary>
    /// <param name="pixels">The validated packed top-down RGBA8 input.</param>
    /// <param name="size">The validated image dimensions.</param>
    /// <param name="destination">The writer receiving the EPS document.</param>
    /// <param name="cancellationToken">Cancels output before the header or between hex lines.</param>
    internal static void Encode(ReadOnlySpan<byte> pixels, ImageSize size, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var sampleLines = ((pixels.Length - 1) / SourceBytesPerLine) + 1;
        WriteHeader(size, sampleLines + NonSampleLines, destination);
        WriteSamples(pixels, destination, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        destination.Write(">\n%%EndData\ngrestore\nshowpage\n%%Trailer\n%%EOF\n"u8);
    }

    /// <summary>Writes the document structuring conventions header and the image dictionary before the counted data block.</summary>
    /// <param name="size">The image dimensions and corresponding bounding box in points.</param>
    /// <param name="dataLines">The number of complete lines between BeginData and EndData.</param>
    /// <param name="destination">The writer receiving the EPS document.</param>
    /// <exception cref="InvalidOperationException">The header exceeds its reserved capacity.</exception>
    private static void WriteHeader(ImageSize size, int dataLines, IBufferWriter<byte> destination)
    {
        // EPSF 3.0 §2 and Adobe PostScript Language Reference §4.10. The image matrix maps the upper-left user-space edge to source row zero.
        // Retain the filter on the operand stack so flushfile consumes its terminator even if image does not request more samples.
        var written = Utf8.TryWrite(
            destination.GetSpan(HeaderCapacity),
            CultureInfo.InvariantCulture,
            $$"""
            %!PS-Adobe-3.0 EPSF-3.0
            %%BoundingBox: 0 0 {{size.Width}} {{size.Height}}
            %%Pages: 1
            %%LanguageLevel: 2
            %%DocumentData: Clean7Bit
            %%EndComments
            %%Page: 1 1
            gsave
            /DeviceRGB setcolorspace
            <<
              /ImageType 1
              /Width {{size.Width}}
              /Height {{size.Height}}
              /BitsPerComponent 8
              /Decode [0 1 0 1 0 1]
              /ImageMatrix [1 0 0 -1 0 {{size.Height}}]
              /DataSource currentfile /ASCIIHexDecode filter
            >>
            dup /DataSource get exch
            %%BeginData: {{dataLines}} Hex Lines
            { image flushfile } exec

            """,
            out var length);
        if (!written)
        {
            throw new InvalidOperationException("The EPS header exceeds its reserved capacity.");
        }

        destination.Advance(length);
    }

    /// <summary>Converts bounded RGBA blocks into portable, evenly wrapped ASCIIHex RGB samples.</summary>
    /// <param name="source">The packed RGBA8 scanlines.</param>
    /// <param name="destination">The writer positioned at the first digit of image data.</param>
    /// <param name="cancellationToken">Cancels between complete data lines.</param>
    /// <exception cref="InvalidOperationException">The hexadecimal converter exceeds the reserved line capacity.</exception>
    private static void WriteSamples(ReadOnlySpan<byte> source, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        Span<byte> redGreenBlue = stackalloc byte[PixelsPerLine * RedGreenBlueBytesPerPixel];
        while (!source.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var sourceLength = Math.Min(source.Length, SourceBytesPerLine);
            var redGreenBlueLength = (sourceLength / ImageSize.PixelBytes) * RedGreenBlueBytesPerPixel;
            var packed = redGreenBlue[..redGreenBlueLength];
            PackedRedGreenBlueSamples.Copy(source[..sourceLength], packed, blueGreenRed: false, Vector128.IsHardwareAccelerated);
            var line = destination.GetSpan((redGreenBlueLength * DigitsPerByte) + 1);
            if (!Convert.TryToHexString(packed, line, out var digitCount))
            {
                throw new InvalidOperationException("The EPS sample data exceeds its reserved line capacity.");
            }

            line[digitCount] = (byte)'\n';
            destination.Advance(digitCount + 1);
            source = source[sourceLength..];
        }
    }
}
