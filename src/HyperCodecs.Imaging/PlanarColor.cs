// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>The red, green and blue of eight pixels, one channel per vector, so every lane is a different pixel.</summary>
/// <param name="Red">The red channels.</param>
/// <param name="Green">The green channels.</param>
/// <param name="Blue">The blue channels.</param>
[DebuggerDisplay("PlanarColor Red {Red}, Green {Green}, Blue {Blue}")]
internal readonly record struct PlanarColor(Vector256<float> Red, Vector256<float> Green, Vector256<float> Blue);
