// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Containers.MpegTs;

namespace HyperCodecs.Containers.MpegProgram;

/// <summary>Opens an MPEG-1 Systems or MPEG-2 program stream (<c>.mpg</c>, <c>.mpeg</c>, <c>.vob</c>) as a container of all the streams this library reads.</summary>
internal static class MpegProgramContainer
{
    /// <summary>Checks for an MPEG pack header and indexes the packets of its streams.</summary>
    /// <param name="stream">The program stream, positioned at its first pack.</param>
    /// <returns>
    /// The container, or null when the stream cannot seek, is not a program stream or holds no stream this library reads. The
    /// stream position is restored, and a container owns the stream.
    /// </returns>
    internal static MpegTsContainer? TryOpen(Stream stream)
    {
        if (!stream.CanSeek)
        {
            return null;
        }

        var beginning = stream.Position;
        var file = new FileWindow(stream);
        try
        {
            var data = file.Get(beginning, sizeof(uint));
            if (data.Length >= sizeof(uint) && BinaryPrimitives.ReadUInt32BigEndian(data) == MpegProgramPackHeader.StartCode)
            {
                return new(stream, MpegProgramIndexReader.Read(file, stream, beginning, CancellationToken.None));
            }
        }
        catch (InvalidDataException)
        {
            // A failed probe leaves the original stream usable by other readers.
        }
        finally
        {
            file.Release();
            stream.Position = beginning;
        }

        return null;
    }
}
