// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>A cursor hotspot measured from the upper-left pixel.</summary>
/// <param name="X">The zero-based column.</param>
/// <param name="Y">The zero-based row.</param>
[DebuggerDisplay("({X}, {Y})")]
public readonly record struct XpmHotspot(int X, int Y);
