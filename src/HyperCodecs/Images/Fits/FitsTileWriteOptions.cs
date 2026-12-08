// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The selected tiled image encoding and whether it starts a FITS file.</summary>
/// <param name="Compression">The primary tile codec.</param>
/// <param name="WithPrimary">Whether to start with an empty primary header data unit.</param>
/// <param name="HCompressScale">The absolute HCOMPRESS quantization step.</param>
/// <param name="Quantization">The optional floating-point compression settings.</param>
internal readonly record struct FitsTileWriteOptions(FitsTileCompression Compression, bool WithPrimary, int HCompressScale, FitsQuantizedEncodingOptions? Quantization);
