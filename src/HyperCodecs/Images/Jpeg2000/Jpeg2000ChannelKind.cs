// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Identifies the sample role of a logical channel in CDEF.</summary>
public enum Jpeg2000ChannelKind
{
    /// <summary>Samples belong to the associated colour.</summary>
    Color = 0,

    /// <summary>Samples are opacity and the associated colours are not premultiplied.</summary>
    Opacity = 1,

    /// <summary>The associated colours are premultiplied by the opacity samples.</summary>
    PremultipliedOpacity = 2,

    /// <summary>The colour is application-defined, with an application-defined association, in a JPH file (T.814 D.6.3).</summary>
    ApplicationDefined = 3,

    /// <summary>The channel has no specified role.</summary>
    Unspecified = ushort.MaxValue,
}
