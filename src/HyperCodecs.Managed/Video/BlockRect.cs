// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs;

/// <summary>A rectangle of samples in a plane.</summary>
/// <param name="X">The first column.</param>
/// <param name="Y">The first row.</param>
/// <param name="Width">The width in samples.</param>
/// <param name="Height">The height in samples.</param>
[DebuggerDisplay("BlockRect: {X}, {Y}")]
public readonly record struct BlockRect(int X, int Y, int Width, int Height);
