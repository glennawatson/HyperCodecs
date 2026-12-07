// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>The coding mode and truncation position of one precinct band.</summary>
/// <param name="Mode">The prediction and significance coding bits.</param>
/// <param name="Truncation">The number of low bit planes omitted.</param>
internal readonly record struct JpegXsBandCoding(byte Mode, byte Truncation);
