// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Images.Xpm;

namespace HyperCodecs.Images;

/// <summary>Reads metadata specific to XPM images.</summary>
public static class XpmImages
{
    /// <summary>Reads the optional hotspot without decoding pixels.</summary>
    /// <param name="source">The XPM3 C array or XPM2 text.</param>
    /// <param name="cancellationToken">Cancels parsing.</param>
    /// <returns>The stored hotspot, or null if none is declared.</returns>
    /// <exception cref="InvalidDataException">The image header is invalid.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static XpmHotspot? GetHotspot(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        XpmImage.ReadHeader(source, cancellationToken).Hotspot;
}
