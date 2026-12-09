// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Declares colour and opacity metadata without modifying the source samples.</summary>
/// <param name="ColorSpace">The enumerated space. Use Automatic with an embedded profile.</param>
/// <param name="Opacity">The optional final plane's association with the colour planes.</param>
/// <param name="IccProfile">An ICC.1 device-to-PCS profile or empty. JP2 requires a restricted matrix or grayscale profile.</param>
[DebuggerDisplay("{ColorSpace}, opacity = {Opacity}")]
public readonly record struct Jpeg2000FileOptions(Jpeg2000ColorSpace ColorSpace, Jpeg2000AlphaAssociation Opacity, ReadOnlyMemory<byte> IccProfile)
{
    /// <summary>Gets or initializes the registration of the single codestream on a JPX layer grid.</summary>
    public Jpeg2000LayerRegistration? LayerRegistration { get; init; }

    /// <summary>Gets or initializes the explicit parameters for JPX CIELab. Null omits the optional fields.</summary>
    public Jpeg2000CieLabParameters? CieLabParameters { get; init; }

    /// <summary>Gets or initializes the native JPX colour codes that together make a pixel transparent. Requires reversible encoding without an opacity plane.</summary>
    public ReadOnlyMemory<long> ChromaKey { get; init; }
}
