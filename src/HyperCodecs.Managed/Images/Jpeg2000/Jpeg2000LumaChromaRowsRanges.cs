// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds the scale and chroma midpoint of the three logical channels.</summary>
/// <param name="Luma">The luma range.</param>
/// <param name="BlueChroma">The Cb range.</param>
/// <param name="RedChroma">The Cr range.</param>
[DebuggerDisplay("Y = {Luma}, Cb = {BlueChroma}, Cr = {RedChroma}")]
internal readonly record struct Jpeg2000LumaChromaRowsRanges(Jpeg2000LumaChromaRowsRange Luma, Jpeg2000LumaChromaRowsRange BlueChroma, Jpeg2000LumaChromaRowsRange RedChroma);
