// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>How one output colour channel is made from the straight input colour.</summary>
/// <param name="Red">The weight of the input red.</param>
/// <param name="Green">The weight of the input green.</param>
/// <param name="Blue">The weight of the input blue.</param>
/// <param name="Offset">The amount added, as a fraction of full intensity.</param>
[DebuggerDisplay("ImageColorRow {Red} r + {Green} g + {Blue} b + {Offset}")]
public readonly record struct ImageColorRow(float Red, float Green, float Blue, float Offset);
