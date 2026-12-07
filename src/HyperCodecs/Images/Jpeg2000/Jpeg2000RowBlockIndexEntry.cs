// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Locates one coded block and its cache-relative dequantized destination.</summary>
/// <param name="Key">The subband and code-block row.</param>
/// <param name="Region">Its output position, extent, orientation and quantization.</param>
/// <param name="Index">The corresponding retained packet block.</param>
/// <param name="Style">The code-block entropy coding style.</param>
internal readonly record struct Jpeg2000RowBlockIndexEntry(ulong Key, Jpeg2000TileBand Region, int Index, Jpeg2000BlockStyle Style);
