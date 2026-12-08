// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Decodes the slices of a picture job, finishes its filtering, and copies it into its frame.</summary>
internal static class H264PictureRunner
{
    /// <summary>The pixels in a crop unit of 4:2:0 video.</summary>
    private const int CropUnit = 2;

    /// <summary>Runs a job. It does not throw: a failure is kept in the job, and pictures that wait for this one are told it failed.</summary>
    /// <param name="job">The job.</param>
    /// <param name="work">The working memory of the thread running the job.</param>
    internal static void Run(H264PictureJob job, H264SliceWork work)
    {
        try
        {
            job.Picture.ClearData();
            for (var index = 0; index < job.SliceCount; index++)
            {
                DecodeSlice(job.Picture, job.Slice(index), work);
            }

            H264Deblocking.Finish(job.Picture);
            CopyFrame(job.Picture, RequiredState.Value(job.SequenceParameterSet), job.Frame);
        }
        catch (Exception exception)
        {
            job.Picture.AbortDecoding();
            job.Fail(exception);
        }
        finally
        {
            job.Finish();
        }
    }

    /// <summary>Decodes one slice into its picture.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="slice">The slice.</param>
    /// <param name="work">The working memory of the thread.</param>
    private static void DecodeSlice(H264Picture picture, H264SliceJob slice, H264SliceWork work)
    {
        var header = slice.Header;
        var pictureParameterSet = slice.Sets.PictureParameterSet;
        var startingQuantizer = pictureParameterSet.PictureInitialisationQuantiser + header.Tail.QuantiserDelta;
        var rawByteSequencePayload = slice.RawByteSequencePayload.AsSpan(0, slice.Length);
        if (header.IsPredicted || header.IsBidirectional)
        {
            DecodeInterSlice(picture, slice, work);
        }
        else if (pictureParameterSet.ContextAdaptiveBinaryArithmeticCoding)
        {
            var decoder = work.ContextAdaptiveBinaryArithmeticCodingIntra;
            decoder.Bind(picture, pictureParameterSet, slice.Scale, slice.Number, startingQuantizer, work);
            decoder.Decode(rawByteSequencePayload, slice.DataBit, header.FirstMacroblock);
        }
        else
        {
            var decoder = work.ContextAdaptiveVariableLengthCodingIntra;
            decoder.Bind(picture, pictureParameterSet, slice.Scale, slice.Number, startingQuantizer, work.Macroblock);
            decoder.Decode(rawByteSequencePayload, slice.DataBit, header.FirstMacroblock);
        }
    }

    /// <summary>Decodes a P or B slice into its picture.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="slice">The slice.</param>
    /// <param name="work">The working memory of the thread.</param>
    private static void DecodeInterSlice(H264Picture picture, H264SliceJob slice, H264SliceWork work)
    {
        var header = slice.Header;
        var sets = slice.Sets;
        var rawByteSequencePayload = slice.RawByteSequencePayload.AsSpan(0, slice.Length);
        if (header.IsBidirectional)
        {
            DecodeBSlice(picture, slice, new(slice.List0, slice.List1), work);
            return;
        }

        if (sets.PictureParameterSet.ContextAdaptiveBinaryArithmeticCoding)
        {
            var decoder = work.ContextAdaptiveBinaryArithmeticCodingP;
            decoder.Bind(picture, sets.PictureParameterSet, slice.Scale, slice.Number, header, slice.List0);
            decoder.Decode(rawByteSequencePayload, slice.DataBit, header.FirstMacroblock);
            return;
        }

        var contextAdaptiveVariableLengthCoding = work.ContextAdaptiveVariableLengthCodingP;
        contextAdaptiveVariableLengthCoding.Bind(picture, sets.PictureParameterSet, slice.Scale, slice.Number, header, slice.List0);
        contextAdaptiveVariableLengthCoding.Decode(rawByteSequencePayload, slice.DataBit, header.FirstMacroblock);
    }

    /// <summary>Decodes a B slice into its picture.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="slice">The slice.</param>
    /// <param name="lists">The two reference lists.</param>
    /// <param name="work">The working memory of the thread.</param>
    private static void DecodeBSlice(H264Picture picture, H264SliceJob slice, H264ReferenceLists lists, H264SliceWork work)
    {
        var header = slice.Header;
        var rawByteSequencePayload = slice.RawByteSequencePayload.AsSpan(0, slice.Length);
        if (slice.Sets.PictureParameterSet.ContextAdaptiveBinaryArithmeticCoding)
        {
            var decoder = work.ContextAdaptiveBinaryArithmeticCodingB;
            decoder.Bind(picture, slice.Sets, slice.Scale, slice.Number, header, lists);
            decoder.Decode(rawByteSequencePayload, slice.DataBit, header.FirstMacroblock);
            return;
        }

        var contextAdaptiveVariableLengthCoding = work.ContextAdaptiveVariableLengthCodingB;
        contextAdaptiveVariableLengthCoding.Bind(picture, slice.Sets, slice.Scale, slice.Number, header, lists);
        contextAdaptiveVariableLengthCoding.Decode(rawByteSequencePayload, slice.DataBit, header.FirstMacroblock);
    }

    /// <summary>Copies the visible part of a decoded picture into a frame.</summary>
    /// <param name="picture">The picture.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set, which gives the cropping.</param>
    /// <param name="frame">The frame, of the size of the visible part.</param>
    private static void CopyFrame(H264Picture picture, H264SequenceParameterSet sequenceParameterSet, VideoFrame frame)
    {
        var left = CropUnit * sequenceParameterSet.Crop.Left;
        var top = CropUnit * sequenceParameterSet.Crop.Top;
        for (var row = 0; row < frame.Height; row++)
        {
            Array.Copy(picture.Luma, ((top + row) * picture.LumaStride) + left, frame.Y, row * frame.Width, frame.Width);
        }

        for (var row = 0; row < frame.ChromaHeight; row++)
        {
            var source = (((top >> 1) + row) * picture.ChromaStride) + (left >> 1);
            Array.Copy(picture.Blue, source, frame.U, row * frame.ChromaWidth, frame.ChromaWidth);
            Array.Copy(picture.Red, source, frame.V, row * frame.ChromaWidth, frame.ChromaWidth);
        }
    }
}
