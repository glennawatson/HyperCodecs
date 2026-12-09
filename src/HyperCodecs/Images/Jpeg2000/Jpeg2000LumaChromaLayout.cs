// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Identifies the three logical channels in an sYCC or e-sYCC presentation.</summary>
/// <param name="ColorSpace">The sYCC or e-sYCC colour declaration selected by the caller.</param>
/// <param name="Luma">The logical channel carrying luma.</param>
/// <param name="BlueChroma">The logical channel carrying Cb.</param>
/// <param name="RedChroma">The logical channel carrying Cr.</param>
[DebuggerDisplay("{ColorSpace}: {Luma}, {BlueChroma}, {RedChroma}")]
public readonly record struct Jpeg2000LumaChromaLayout(Jpeg2000ColorSpace ColorSpace, int Luma, int BlueChroma, int RedChroma);
