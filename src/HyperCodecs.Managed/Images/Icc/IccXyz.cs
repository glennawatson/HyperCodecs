// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Icc;

/// <summary>D50 tristimulus values in the ICC XYZ connection space.</summary>
/// <param name="X">The X component.</param>
/// <param name="Y">The normalized luminance, interpreted according to the rendering intent.</param>
/// <param name="Z">The Z component.</param>
[DebuggerDisplay("X={X}, Y={Y}, Z={Z}")]
public readonly record struct IccXyz(double X, double Y, double Z);
