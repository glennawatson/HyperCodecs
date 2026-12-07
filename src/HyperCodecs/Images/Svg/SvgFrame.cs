// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Svg;

/// <summary>The transform, viewport and style inherited by descendants.</summary>
/// <param name="Transform">The map from current user space to device space.</param>
/// <param name="Viewport">The current user-coordinate frame.</param>
/// <param name="Style">The presentation values for the current node.</param>
/// <param name="Clip">The enclosing clips, if any.</param>
internal readonly record struct SvgFrame(Matrix3x2 Transform, SvgViewBox Viewport, SvgStyle Style, SvgClip? Clip);
