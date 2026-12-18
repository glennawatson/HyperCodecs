// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes how a JPX CIELab channel maps encoded values to CIELab units.</summary>
/// <param name="Range">The span in CIELab units.</param>
/// <param name="Offset">The offset in native code values, before normalizing by the channel precision.</param>
[DebuggerDisplay("Range = {Range}, offset = {Offset}")]
public readonly record struct Jpeg2000CieLabChannel(uint Range, uint Offset);
