// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperCodecs.Imaging;

/// <summary>A gradient's two defining values.</summary>
/// <param name="Origin">The start point or centre.</param>
/// <param name="Toward">The end point, radius or start angle.</param>
[DebuggerDisplay("GradientGeometry Origin {Origin}, Toward {Toward}")]
internal readonly record struct GradientGeometry(Vector2 Origin, Vector2 Toward);
