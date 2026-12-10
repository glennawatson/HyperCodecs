// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Numerics;

namespace HyperCodecs.Imaging;

/// <summary>One straight piece of a flattened path, in pixel coordinates.</summary>
/// <param name="From">The start.</param>
/// <param name="To">The end.</param>
[DebuggerDisplay("ImagePathSegment {From} to {To}")]
public readonly record struct ImagePathSegment(Vector2 From, Vector2 To);
