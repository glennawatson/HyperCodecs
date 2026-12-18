// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Holds the adapted linear sRGB contributions of white-relative XYZ.</summary>
/// <param name="X">The linear RGB contribution of one unit of white-relative X.</param>
/// <param name="Y">The linear RGB contribution of one unit of white-relative Y.</param>
/// <param name="Z">The linear RGB contribution of one unit of white-relative Z.</param>
internal readonly record struct Jpeg2000LabProjection(Vector256<double> X, Vector256<double> Y, Vector256<double> Z);
