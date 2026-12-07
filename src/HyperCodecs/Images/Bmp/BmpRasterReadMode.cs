// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Bmp;

/// <summary>Controls how a BMP raster handles file bounds and palette indices.</summary>
public enum BmpRasterReadMode
{
    /// <summary>Checks the declared file size and requires every palette index to be defined.</summary>
    Strict = 0,

    /// <summary>Uses the physical file size and maps missing palette entries to the last colour.</summary>
    Compatible = 1,
}
