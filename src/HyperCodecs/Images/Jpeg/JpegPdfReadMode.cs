// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg;

/// <summary>Selects how a PDF JPEG reader handles legacy frames and incomplete scans.</summary>
public enum JpegPdfReadMode
{
    /// <summary>Requires a complete eight-bit frame with one, three or four components.</summary>
    Strict = 0,

    /// <summary>Also reads two-component and 12-bit discrete cosine transform frames, and salvages truncated Huffman scans.</summary>
    Compatible = 1,
}
