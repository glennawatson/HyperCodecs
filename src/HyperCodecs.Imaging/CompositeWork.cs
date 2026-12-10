// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>The Porter-Duff factors and the opacity of one composite.</summary>
/// <param name="Factors">The operator's factors.</param>
/// <param name="Opacity">The layer's opacity.</param>
[DebuggerDisplay("CompositeWork Factors {Factors}, Opacity {Opacity}")]
internal readonly record struct CompositeWork(CompositeFactors Factors, float Opacity);
