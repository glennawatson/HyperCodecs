// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Svg;

/// <summary>The geometric stroke options used during sampling.</summary>
/// <param name="LineCap">The shape of open stroke ends.</param>
/// <param name="LineJoin">The shape of corners.</param>
/// <param name="MiterLimit">The maximum miter length relative to the stroke radius.</param>
internal readonly record struct SvgStrokeStyle(SvgLineCap LineCap, SvgLineJoin LineJoin, float MiterLimit);
