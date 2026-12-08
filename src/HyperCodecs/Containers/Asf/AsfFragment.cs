// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>The part of a media object that one payload holds.</summary>
/// <param name="Offset">The file offset of the payload's data.</param>
/// <param name="Length">The bytes of data.</param>
/// <param name="ObjectOffset">Where the data lies in the media object.</param>
/// <param name="Next">The index of the object's next fragment, or -1 for the last.</param>
internal readonly record struct AsfFragment(long Offset, int Length, int ObjectOffset, int Next);
