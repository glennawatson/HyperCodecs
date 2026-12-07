// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Stores the three kinds of JPEG 2000 header superbox.</summary>
internal ref struct Jpeg2000FileBoxesHeaders
{
    /// <summary>Gets or sets the shared JP2 header.</summary>
    internal Jpeg2000FileBoxesBox Default { get; set; }

    /// <summary>Gets or sets the optional JPX codestream header.</summary>
    internal Jpeg2000FileBoxesBox Codestream { get; set; }

    /// <summary>Gets or sets the optional JPX compositing layer header.</summary>
    internal Jpeg2000FileBoxesBox Layer { get; set; }
}
