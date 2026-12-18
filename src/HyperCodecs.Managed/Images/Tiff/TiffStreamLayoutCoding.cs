// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>The compression and predictor common to seekable TIFF color models.</summary>
/// <param name="Compression">The TIFF compression tag.</param>
/// <param name="HorizontalPrediction">Whether to undo row differencing.</param>
internal readonly record struct TiffStreamLayoutCoding(uint Compression, bool HorizontalPrediction);
