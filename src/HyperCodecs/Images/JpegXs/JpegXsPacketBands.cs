// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXs;

/// <summary>The band range and line of a JPEG XS packet.</summary>
/// <param name="Start">The first band index.</param>
/// <param name="Count">The number of bands.</param>
/// <param name="Line">The packet's line index within each precinct band.</param>
internal readonly record struct JpegXsPacketBands(int Start, int Count, int Line)
{
    /// <summary>Gets the exclusive band index.</summary>
    internal int End => Start + Count;
}
