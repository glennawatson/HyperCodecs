// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Describes a device byte's contribution to the colour lookup table cell address and interpolation.</summary>
/// <param name="Offset">The byte offset contributed by the lower node.</param>
/// <param name="Axis">The selected interval and fraction.</param>
internal readonly record struct IccLookupByteCell(int Offset, IccLookupAxis Axis);
