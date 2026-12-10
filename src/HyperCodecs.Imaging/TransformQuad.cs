// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>Four pixels in a row as floats, two pixels to each 256-bit vector.</summary>
/// <param name="First">The first two pixels.</param>
/// <param name="Second">The last two pixels.</param>
[DebuggerDisplay("TransformQuad First {First}, Second {Second}")]
internal readonly record struct TransformQuad(Vector256<float> First, Vector256<float> Second);
