// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes the optional CIELab parameters in a JPX colour specification.</summary>
/// <param name="Lightness">The L* channel range and offset.</param>
/// <param name="A">The a* channel range and offset.</param>
/// <param name="B">The b* channel range and offset.</param>
/// <param name="IlluminantCode">The four-byte T.801 illuminant code as a big-endian integer.</param>
[DebuggerDisplay("L* = {Lightness}, a* = {A}, b* = {B}, illuminant = {IlluminantCode,x}")]
public readonly record struct Jpeg2000CieLabParameters(Jpeg2000CieLabChannel Lightness, Jpeg2000CieLabChannel A, Jpeg2000CieLabChannel B, uint IlluminantCode);
