// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Associates JP2 colour and opacity with logical image channels.</summary>
/// <param name="Components">The codestream component count declared in IHDR.</param>
/// <param name="Red">The zero-based red or grayscale channel.</param>
/// <param name="Green">The zero-based green or grayscale channel.</param>
/// <param name="Blue">The zero-based blue or grayscale channel.</param>
/// <param name="Opacity">The one-based opacity channel, or zero for opaque output.</param>
/// <param name="Premultiplied">Whether the stored colours have already been multiplied by the opacity.</param>
internal readonly record struct Jp2Channels(int Components, byte Red, byte Green, byte Blue, byte Opacity, bool Premultiplied)
{
    /// <summary>Gets the selected COLR enumeration when the output needs a YCC conversion.</summary>
    internal Jpeg2000ColorSpace ColorSpace { get; init; }

    /// <summary>Gets whether the colour components have the order required by Annex G.</summary>
    internal bool IsRedGreenBlueOrder => Red == 0 && Green == 1 && Blue == Jpeg2000Header.ColorComponents - 1;

    /// <summary>Gets whether one component supplies all three output colours.</summary>
    internal bool IsGray => Red == Green && Green == Blue;

    /// <summary>Gets whether the ordinary opaque packing path can handle these channels.</summary>
    internal bool IsDefault => Opacity == 0 && IsCanonicalOrder;

    /// <summary>Gets whether all components are the required colours in their usual order.</summary>
    private bool IsCanonicalOrder => Components == 1 || (Components == Jpeg2000Header.ColorComponents && IsRedGreenBlueOrder);

    /// <summary>Creates the implicit channel order for opaque colour data.</summary>
    /// <param name="colors">The positive number of device colour channels.</param>
    /// <returns>The corresponding opaque channel map.</returns>
    internal static Jp2Channels Opaque(int colors) => new(colors, 0, (byte)Math.Min(1, colors - 1), (byte)Math.Min(Jpeg2000Header.ColorComponents - 1, colors - 1), 0, false);
}
