// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Av1;

/// <summary>The presentation and independence flags at the start of an AV1 frame.</summary>
/// <param name="Kind">The encoded frame type.</param>
/// <param name="Show">Whether this picture is presented immediately.</param>
/// <param name="Showable">Whether a later header may also display the retained picture.</param>
/// <param name="ErrorResilient">Whether adaptive frame state is reset.</param>
internal readonly record struct Av1FramePicture(Av1FrameKind Kind, bool Show, bool Showable, bool ErrorResilient)
{
    /// <summary>Gets a value indicating whether the frame uses intra syntax.</summary>
    internal bool Intra => Kind is Av1FrameKind.Key or Av1FrameKind.IntraOnly;
}
