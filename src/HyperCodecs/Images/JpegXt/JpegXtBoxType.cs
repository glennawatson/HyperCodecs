// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXt;

/// <summary>JPEG XT box types defined by ISO/IEC 18477.</summary>
internal enum JpegXtBoxType : uint
{
    /// <summary>No known box type.</summary>
    None = 0,

    /// <summary>The alpha refinement scans.</summary>
    AlphaRefinement = 0x4146494E,

    /// <summary>The alpha JPEG codestream.</summary>
    Alpha = 0x414C4641,

    /// <summary>The alpha compositing method and matte colour.</summary>
    AlphaComposition = 0x414D554C,

    /// <summary>The alpha residual codestream.</summary>
    AlphaResidual = 0x41524553,

    /// <summary>The alpha residual refinement scans.</summary>
    AlphaResidualRefinement = 0x41525246,

    /// <summary>The alpha merging specification.</summary>
    AlphaSpecification = 0x41535043,

    /// <summary>A parametric point transform.</summary>
    Curve = 0x43555256,

    /// <summary>The base colour refinement scans.</summary>
    Refinement = 0x46494E45,

    /// <summary>The base discrete cosine transform selector.</summary>
    BaseDiscreteCosineTransform = 0x4C444354,

    /// <summary>The base nonlinear lookup table selectors.</summary>
    BasePointTables = 0x4C505453,

    /// <summary>The base colour transformation selector.</summary>
    BaseTransform = 0x4C545246,

    /// <summary>The output conversion parameters.</summary>
    OutputConversion = 0x4F434F4E,

    /// <summary>The colour residual codestream.</summary>
    Residual = 0x52455349,

    /// <summary>The colour residual refinement scans.</summary>
    ResidualRefinement = 0x5246494E,

    /// <summary>The refinement bit counts.</summary>
    RefinementSpecification = 0x52535043,

    /// <summary>The colour merging specification.</summary>
    ColorSpecification = 0x53504543,

    /// <summary>An integer lookup table.</summary>
    Tone = 0x544F4E45,

    /// <summary>The file type and profile brands.</summary>
    FileType = 0x66747970,
}
