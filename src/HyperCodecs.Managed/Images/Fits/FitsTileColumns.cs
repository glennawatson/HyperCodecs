// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The tile data columns in an image table (Tiled Image Convention section 3).</summary>
/// <param name="Compressed">The required compressed byte array.</param>
/// <param name="GzipFallback">The optional lossless gzip fallback.</param>
/// <param name="RawFallback">The optional legacy uncompressed array.</param>
/// <param name="Scale">The optional floating-point scale column.</param>
/// <param name="Zero">The optional floating-point zero point column.</param>
/// <param name="Blank">The optional 32-bit undefined-pixel sentinel column.</param>
internal readonly record struct FitsTileColumns(
    FitsTileColumn Compressed,
    FitsTileColumn GzipFallback,
    FitsTileColumn RawFallback,
    FitsTileColumn Scale,
    FitsTileColumn Zero,
    FitsTileColumn Blank);
