// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXr;

/// <summary>The common flags and stored dimensions of a JPEG XR codestream.</summary>
/// <param name="Size">The image dimensions before the display transform.</param>
/// <param name="Orientation">The codestream's display transform; a file directory can override it.</param>
/// <param name="Colour">The output color format code from T.832 Table 22.</param>
/// <param name="Depth">The output bit-depth code from T.832 Table 23.</param>
/// <param name="Flags">The header's coding flags in bitstream order.</param>
internal readonly record struct JpegXrImageHeader(ImageSize Size, JpegXrOrientation Orientation, uint Colour, uint Depth, uint Flags);
