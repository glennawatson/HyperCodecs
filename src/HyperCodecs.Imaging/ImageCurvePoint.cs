// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A point a tone curve passes through.</summary>
/// <param name="Input">The channel value in.</param>
/// <param name="Output">The channel value out.</param>
[DebuggerDisplay("ImageCurvePoint {Input} to {Output}")]
public readonly record struct ImageCurvePoint(byte Input, byte Output);
