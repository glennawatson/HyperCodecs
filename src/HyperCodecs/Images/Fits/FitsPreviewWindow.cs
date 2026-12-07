// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images;

/// <summary>A finite physical-value interval for projecting samples to grayscale.</summary>
/// <param name="Black">The physical value displayed as black.</param>
/// <param name="White">The larger physical value displayed as white.</param>
[DebuggerDisplay("{Black} to {White}")]
public readonly record struct FitsPreviewWindow(double Black, double White);
