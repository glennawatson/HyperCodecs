// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A band of destination rows.</summary>
/// <param name="Top">The first row.</param>
/// <param name="Bottom">The row after the last.</param>
[DebuggerDisplay("LayerBand Top {Top}, Bottom {Bottom}")]
internal readonly record struct LayerBand(int Top, int Bottom);
