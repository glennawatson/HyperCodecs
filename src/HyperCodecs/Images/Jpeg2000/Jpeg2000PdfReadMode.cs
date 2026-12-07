// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Controls recovery at the physical end of an embedded JPEG 2000 codestream.</summary>
public enum Jpeg2000PdfReadMode
{
    /// <summary>Requires all tile-parts and the end-of-codestream marker.</summary>
    Strict = 0,

    /// <summary>Recovers complete packets and supplies neutral samples for missing tiles when the input ends early.</summary>
    Compatible = 1,
}
