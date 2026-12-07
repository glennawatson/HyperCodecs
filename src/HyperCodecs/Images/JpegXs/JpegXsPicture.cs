// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>The geometry and coding parameters of a JPEG XS picture.</summary>
/// <param name="Size">The picture dimensions.</param>
/// <param name="CodestreamBytes">The declared codestream length, or zero for variable rate.</param>
/// <param name="PrecinctWidth">The number of width units per precinct, or zero for one column.</param>
/// <param name="SliceHeight">The number of precinct rows per slice.</param>
/// <param name="Components">The number of components.</param>
/// <param name="Coding">The wavelet and packet coding parameters.</param>
internal readonly record struct JpegXsPicture(
    ImageSize Size,
    uint CodestreamBytes,
    int PrecinctWidth,
    int SliceHeight,
    int Components,
    JpegXsCoding Coding);
