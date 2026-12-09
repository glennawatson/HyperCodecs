// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Containers.Asf;

/// <summary>The object and stream type identifiers of the ASF specification that the reader uses.</summary>
internal static class AsfGuids
{
    /// <summary>The header object, which holds the file's properties and streams.</summary>
    internal static readonly Guid Header = new("75B22630-668E-11CF-A6D9-00AA0062CE6C");

    /// <summary>The data object, which holds the data packets.</summary>
    internal static readonly Guid Data = new("75B22636-668E-11CF-A6D9-00AA0062CE6C");

    /// <summary>The simple index object, which gives key frame packets at fixed time steps.</summary>
    internal static readonly Guid SimpleIndex = new("33000890-E5B1-11CF-89F4-00A0C90349CB");

    /// <summary>The index object, which gives data offsets at fixed time steps for each indexed stream.</summary>
    internal static readonly Guid Index = new("D6E229D3-35DA-11D1-9034-00A0C90349BE");

    /// <summary>The file properties object.</summary>
    internal static readonly Guid FileProperties = new("8CABDCA1-A947-11CF-8EE4-00C00C205365");

    /// <summary>The stream properties object.</summary>
    internal static readonly Guid StreamProperties = new("B7DC0791-A9B7-11CF-8EE6-00C00C205365");

    /// <summary>The header extension object, which holds further header objects.</summary>
    internal static readonly Guid HeaderExtension = new("5FBF03B5-A92E-11CF-8EE3-00C00C205365");

    /// <summary>The extended stream properties object.</summary>
    internal static readonly Guid ExtendedStreamProperties = new("14E6A5CB-C672-4332-8399-A96952065B5A");

    /// <summary>The stream type of sound.</summary>
    internal static readonly Guid AudioMedia = new("F8699E40-5B4D-11CF-A8FD-00805F5C442B");

    /// <summary>The stream type of pictures.</summary>
    internal static readonly Guid VideoMedia = new("BC19EFC0-5B4D-11CF-A8FD-00805F5C442B");
}
