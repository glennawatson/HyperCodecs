// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Imaging;

/// <summary>A resampling curve placed over one result pixel.</summary>
/// <param name="Centre">The result pixel's centre in source coordinates.</param>
/// <param name="Radius">The curve's reach in source pixels, after widening.</param>
/// <param name="Stretch">How much the curve is widened for reduction, at least one.</param>
/// <param name="Kernel">The curve.</param>
[DebuggerDisplay("ResampleCurve Centre {Centre}, Radius {Radius}, Stretch {Stretch}, Kernel {Kernel}")]
internal readonly record struct ResampleCurve(double Centre, double Radius, double Stretch, ImageResampleKernel Kernel);
