// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Svg;

namespace HyperCodecs.Images.Eps;

/// <summary>A copy of the graphics state saved by PostScript gsave.</summary>
/// <param name="Pen">The saved paint and transform.</param>
/// <param name="Path">The copied path at the time of the save.</param>
internal readonly record struct EpsDrawFrame(EpsPen Pen, SvgPathState? Path);
