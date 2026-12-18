// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The fields of a video object plane header (ISO/IEC 14496-2 section 6.2.5) that the picture decoder needs.</summary>
/// <param name="Type">The coding type.</param>
/// <param name="ModuloTimeBase">The whole seconds the time base advanced since the previous anchor.</param>
/// <param name="TimeIncrement">The time increment within the second.</param>
/// <param name="IsCoded">Whether the plane has macroblock data; a plane that is not coded repeats the previous picture.</param>
/// <param name="NoRounding">Whether half sample interpolation rounds down instead of up.</param>
/// <param name="ConstantCoefficientThreshold">The quantiser below which intra blocks code their constant coefficient separately.</param>
/// <param name="TopFieldFirst">Whether the top field is displayed first.</param>
/// <param name="AlternateVerticalScan">Whether blocks use the alternate vertical scan.</param>
/// <param name="Warp">The warping point displacements of a sprite picture.</param>
/// <param name="Quantiser">The initial quantiser.</param>
/// <param name="ForwardCode">The forward motion vector range code, from 1 to 7.</param>
/// <param name="BackwardCode">The backward motion vector range code, from 1 to 7.</param>
internal readonly record struct Mpeg4PlaneHeader(
    Mpeg4PictureType Type,
    int ModuloTimeBase,
    int TimeIncrement,
    bool IsCoded,
    bool NoRounding,
    int ConstantCoefficientThreshold,
    bool TopFieldFirst,
    bool AlternateVerticalScan,
    Mpeg4WarpPoints Warp,
    int Quantiser,
    int ForwardCode,
    int BackwardCode);
