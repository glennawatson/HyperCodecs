// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Icc;

/// <summary>Identifies the encoding and device described by an ICC profile.</summary>
/// <param name="Length">The declared profile length in bytes.</param>
/// <param name="MajorVersion">The major ICC profile version.</param>
/// <param name="DeviceClass">The four-character device class signature as a big-endian integer.</param>
/// <param name="ColorSpace">The four-character device color space signature as a big-endian integer.</param>
/// <param name="ProfileConnectionSpace">The four-character profile connection space signature as a big-endian integer.</param>
[DebuggerDisplay("ICC v{MajorVersion}, {Length} bytes")]
public readonly record struct IccProfileHeader(int Length, byte MajorVersion, uint DeviceClass, uint ColorSpace, uint ProfileConnectionSpace);
