// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes one association in a CDEF box (T.800 I.5.3.6 and T.801 M.11.7.5).</summary>
/// <param name="Channel">The zero-based logical channel, after component mapping.</param>
/// <param name="Kind">How to interpret the mapped samples.</param>
/// <param name="Association">Zero for the entire image, a one-based colour number, or 65535 for no specified association.</param>
[DebuggerDisplay("Channel {Channel}: {Kind}, association {Association}")]
public readonly record struct Jpeg2000ChannelDefinition(ushort Channel, Jpeg2000ChannelKind Kind, ushort Association);
