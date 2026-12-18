// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Tiff;

/// <summary>Describes the packed layout used to write decoded sample rows.</summary>
/// <param name="Format">The destination pixel layout.</param>
/// <param name="Conversion">The precision rule for converting samples.</param>
internal readonly record struct TiffRasterOutput(TiffRasterFormat Format, TiffRasterConversion Conversion);
