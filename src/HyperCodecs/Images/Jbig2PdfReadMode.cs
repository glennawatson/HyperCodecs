// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images;

/// <summary>Controls recovery from invalid data in an embedded JBIG2 page.</summary>
public enum Jbig2PdfReadMode
{
    /// <summary>Rejects invalid halftone pattern indexes.</summary>
    Strict = 0,

    /// <summary>Clamps invalid halftone indexes and treats a nonempty page shorter than any segment header as white.</summary>
    Compatible = 1,
}
