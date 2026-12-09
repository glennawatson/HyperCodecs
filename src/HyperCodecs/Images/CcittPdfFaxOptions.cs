// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>Describes the raster and framing of a PDF CCITTFaxDecode stream.</summary>
/// <param name="Size">The visible width and the number of rows to encode or the row capacity to decode.</param>
/// <param name="EncodingScheme">Negative for Group 4, zero for one-dimensional Group 3, or positive for mixed Group 3.</param>
/// <param name="EndOfLine">Whether each line carries a synchronization code.</param>
/// <param name="EncodedByteAlign">Whether scan lines use zero fill to start on a byte boundary.</param>
/// <param name="EndOfBlock">Whether to write or require the end marker appropriate for the coding.</param>
/// <param name="BlackIsOne">Whether a set bit represents black in the packed raster.</param>
[DebuggerDisplay("{Size.Width} x {Size.Height}: encoding scheme {EncodingScheme}")]
public readonly record struct CcittPdfFaxOptions(ImageSize Size, int EncodingScheme, bool EndOfLine, bool EncodedByteAlign, bool EndOfBlock, bool BlackIsOne)
{
    /// <summary>Gets the total number of damaged rows allowed in Group 3 decoding with end-of-line markers. The default is zero.</summary>
    public int DamagedRowsBeforeError { get; init; }

    /// <summary>Gets the number of packed bytes in the raster, including each row's padding.</summary>
    public int PackedByteCount => Layout.PackedByteCount;

    /// <summary>Gets the packed row geometry without changing the PDF framing.</summary>
    internal CcittFaxOptions Layout => new(Size, CcittFaxCompression.Group4, false);
}
