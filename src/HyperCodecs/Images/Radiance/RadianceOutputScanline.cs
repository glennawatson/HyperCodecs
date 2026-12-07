// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Radiance;

/// <summary>A scanline's placement in the caller's output buffer.</summary>
/// <param name="Offset">The destination index of the first pixel.</param>
/// <param name="Stride">The signed distance between successive pixels.</param>
/// <param name="Length">The number of pixels on the scanline.</param>
internal readonly record struct RadianceOutputScanline(int Offset, int Stride, int Length);
