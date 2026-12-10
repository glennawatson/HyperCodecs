// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperCodecs.Imaging;

/// <summary>How a path is placed and filled.</summary>
/// <param name="Transform">The transform from path coordinates to pixel coordinates.</param>
/// <param name="Rule">The fill rule.</param>
[DebuggerDisplay("ShapeOptions Transform {Transform}, Rule {Rule}")]
internal readonly record struct ShapeOptions(Matrix3x2 Transform, ImageFillRule Rule);
