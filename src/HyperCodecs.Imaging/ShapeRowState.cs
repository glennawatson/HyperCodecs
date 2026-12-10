// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>Where the rasteriser is in its edges.</summary>
/// <param name="Active">The edges crossing the current row.</param>
/// <param name="Next">The first edge not yet reached.</param>
[DebuggerDisplay("ShapeRowState Active {Active}, Next {Next}")]
internal readonly record struct ShapeRowState(int Active, int Next);
