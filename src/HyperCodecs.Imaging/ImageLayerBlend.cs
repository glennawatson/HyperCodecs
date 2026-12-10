// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Imaging;

/// <summary>How a layer's colour mixes with the colour beneath it, as W3C Compositing and Blending Level 1 section 10 defines.</summary>
public enum ImageLayerBlend
{
    /// <summary>The layer's colour.</summary>
    Normal = 0,

    /// <summary>The colours multiplied, which always darkens.</summary>
    Multiply = 1,

    /// <summary>The inverse of the inverses multiplied, which always lightens.</summary>
    Screen = 2,

    /// <summary>Multiply or screen, chosen by the colour beneath.</summary>
    Overlay = 3,

    /// <summary>The darker of the two colours.</summary>
    Darken = 4,

    /// <summary>The lighter of the two colours.</summary>
    Lighten = 5,

    /// <summary>Brightens the colour beneath to reflect the layer.</summary>
    ColorDodge = 6,

    /// <summary>Darkens the colour beneath to reflect the layer.</summary>
    ColorBurn = 7,

    /// <summary>Multiply or screen, chosen by the layer's colour.</summary>
    HardLight = 8,

    /// <summary>A softer hard light.</summary>
    SoftLight = 9,

    /// <summary>The difference between the colours.</summary>
    Difference = 10,

    /// <summary>A lower-contrast difference.</summary>
    Exclusion = 11,

    /// <summary>The layer's hue with the saturation and luminosity beneath.</summary>
    Hue = 12,

    /// <summary>The layer's saturation with the hue and luminosity beneath.</summary>
    Saturation = 13,

    /// <summary>The layer's hue and saturation with the luminosity beneath.</summary>
    Color = 14,

    /// <summary>The layer's luminosity with the hue and saturation beneath.</summary>
    Luminosity = 15,
}
