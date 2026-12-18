// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using HyperCodecs;
using HyperCodecs.Video;

namespace HyperCodecs.Platform.Video.MediaFoundation;

/// <summary>
/// Decodes H.264 and H.265 pictures with the decoder Windows provides, through Media Foundation. The pictures are given as the
/// byte stream with start codes that the Windows decoders take, with the parameter sets in front of each key picture, and
/// come back in the order they are shown.
/// </summary>
[DebuggerDisplay("MediaFoundationDecoder: {Width}x{Height}")]
internal sealed unsafe class MediaFoundationDecoder : VideoDecoder
{
    /// <summary>The number of 100 nanosecond units in a second, which is how Media Foundation counts time.</summary>
    private const double TicksPerSecond = 10_000_000;

    /// <summary>The HRESULT for pictures that are too big to hold (<c>E_OUTOFMEMORY</c>).</summary>
    private const int PicturesTooBig = unchecked((int)0x8007000E);

    /// <summary>The bytes of a sample of 4:2:0 pictures for each pixel, as a share: three halves.</summary>
    private const int ChromaShare = 3;

    /// <summary>The divisor of <see cref="ChromaShare"/>.</summary>
    private const int ChromaDivisor = 2;

    /// <summary>The transform that decodes.</summary>
    private readonly VideoTransform _transform;

    /// <summary>The bytes of each NAL unit's length in front of it in the packets.</summary>
    private readonly int _lengthSize;

    /// <summary>The parameter sets of the track's configuration, as a byte stream.</summary>
    private readonly byte[] _parameterSets;

    /// <summary>The byte stream of the picture being given to the decoder.</summary>
    private readonly ArrayBufferWriter<byte> _stream = new();

    /// <summary>The sample the decoder fills with a picture.</summary>
    private ComHandle _outputSample;

    /// <summary>The buffer of the output sample.</summary>
    private ComHandle _outputBuffer;

    /// <summary>Whether the parameter sets must go in front of the next picture.</summary>
    private bool _needSets = true;

    /// <summary>Initializes a new instance of the <see cref="MediaFoundationDecoder"/> class.</summary>
    /// <param name="track">The track.</param>
    /// <param name="transform">The transform that decodes.</param>
    /// <param name="lengthSize">The bytes of each NAL unit's length.</param>
    /// <param name="parameterSets">The parameter sets as a byte stream.</param>
    /// <param name="outputBuffer">The buffer of the output sample, which the decoder takes over.</param>
    /// <param name="outputSample">The sample the decoder fills with a picture, which the decoder takes over.</param>
    private MediaFoundationDecoder(MediaTrack track, VideoTransform transform, int lengthSize, byte[] parameterSets, ComHandle outputBuffer, ComHandle outputSample)
        : base(track.Width, track.Height)
    {
        _transform = transform;
        _lengthSize = lengthSize;
        _parameterSets = parameterSets;
        _outputBuffer = outputBuffer;
        _outputSample = outputSample;
    }

    /// <inheritdoc/>
    public override void Decode(MediaPacket packet, List<VideoFrame> output)
    {
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(output);
        _stream.ResetWrittenCount();
        if (_needSets || packet.IsKey)
        {
            _stream.Write(_parameterSets);
            _needSets = false;
        }

        if (!AnnexB.WriteUnits(packet.Data, _lengthSize, _stream))
        {
            throw new InvalidDataException("A packet of pictures is not valid.");
        }

        var result = Submit(packet.Time, packet.Duration);
        if (result == VideoTransform.NotAccepting)
        {
            Drain(output);
            result = Submit(packet.Time, packet.Duration);
        }

        Check(result, "Windows did not accept a picture");
        Drain(output);
    }

    /// <inheritdoc/>
    public override void Flush(List<VideoFrame> output)
    {
        ArgumentNullException.ThrowIfNull(output);
        _transform.Message(VideoTransform.MessageDrain);
        Drain(output);
    }

    /// <inheritdoc/>
    public override void Reset()
    {
        _transform.Message(VideoTransform.MessageFlush);
        _needSets = true;
    }

    /// <summary>Makes a decoder for a track.</summary>
    /// <param name="track">The track.</param>
    /// <param name="failure">Receives why no decoder was made, when none was.</param>
    /// <returns>The decoder, or <see langword="null"/> when this is not Windows, the coding is not H.264 or H.265, or Windows has no decoder for it.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static MediaFoundationDecoder? TryCreate(MediaTrack track, out DecoderFailure failure) => TryCreate(track, VideoTransform.Open, out failure);

    /// <summary>Makes a decoder for a track on a transform the caller opens.</summary>
    /// <param name="track">The track.</param>
    /// <param name="open">Opens the transform for the coding and size.</param>
    /// <param name="failure">Receives why no decoder was made, when none was.</param>
    /// <returns>The decoder, or <see langword="null"/> when this is not Windows, the coding is not H.264 or H.265, or the transform could not be opened.</returns>
    internal static MediaFoundationDecoder? TryCreate(MediaTrack track, VideoTransformOpener open, out DecoderFailure failure)
    {
        ArgumentNullException.ThrowIfNull(track);
        var subtype = SubtypeOf(track);
        var sets = new ArrayBufferWriter<byte>();
        var lengthSize = AnnexB.LengthSize(track.Codec, track.Configuration.Span);
        if (subtype == Guid.Empty || lengthSize == 0 || !AnnexB.WriteParameterSets(track.Codec, track.Configuration.Span, sets))
        {
            failure = new("The track is not one Media Foundation can be given", 0);
            return null;
        }

        var transform = open(subtype, track.Width, track.Height, out failure);
        if (transform is null)
        {
            return null;
        }

        try
        {
            MakeOutput(transform, out var outputBuffer, out var outputSample);
            return new(track, transform, lengthSize, sets.WrittenSpan.ToArray(), outputBuffer, outputSample);
        }
        catch (InvalidDataException exception)
        {
            failure = new("The output sample could not be made", exception.HResult);
            transform.Dispose();
            return null;
        }
    }

    /// <inheritdoc/>
    protected override void Dispose(bool disposing)
    {
        _outputSample.Dispose();
        _outputBuffer.Dispose();
        _transform.Dispose();
    }

    /// <summary>Finds the Media Foundation subtype of a track's coding.</summary>
    /// <param name="track">The track.</param>
    /// <returns>The subtype, or <see cref="Guid.Empty"/> when Media Foundation cannot be used for the track.</returns>
    private static Guid SubtypeOf(MediaTrack track) => !OperatingSystem.IsWindows() || track.Kind != MediaTrackKind.Video || track.Width <= 0 || track.Height <= 0
        ? Guid.Empty
        : track.Codec switch
        {
            MediaCodec.H264 => MediaFoundationIdentifiers.H264Subtype,
            MediaCodec.H265 => MediaFoundationIdentifiers.HevcSubtype,
            _ => Guid.Empty,
        };

    /// <summary>Makes the sample a transform fills, sized for the pictures it gives.</summary>
    /// <param name="transform">The transform.</param>
    /// <param name="outputBuffer">Receives the buffer of the sample.</param>
    /// <param name="outputSample">Receives the sample.</param>
    /// <exception cref="InvalidDataException">Windows could not make the sample. A handle already made is let go by its finalizer.</exception>
    private static void MakeOutput(VideoTransform transform, out ComHandle outputBuffer, out ComHandle outputSample)
    {
        // The size is worked out in 64 bits because a stride and height that Windows reports can overflow 32.
        var size = transform.OutputSize > 0 ? transform.OutputSize : (long)transform.OutputStride * transform.OutputHeight * ChromaShare / ChromaDivisor;
        Check(size <= int.MaxValue ? 0 : PicturesTooBig, "The pictures Windows gives are too big to hold");
        void* buffer;
        void* sample;
        Check(NativeMethods.MediaFoundationCreateMemoryBuffer((uint)size, &buffer), "Windows could not make a buffer for the pictures");
        outputBuffer = new(buffer);
        Check(NativeMethods.MediaFoundationCreateSample(&sample), "Windows could not make a sample for the pictures");
        outputSample = new(sample);
        Check(Com.AddBuffer(sample, buffer), "Windows could not fill a sample with the buffer for the pictures");
    }

    /// <summary>Throws when a Media Foundation call failed.</summary>
    /// <param name="result">The HRESULT of the call.</param>
    /// <param name="operation">What went wrong when it failed.</param>
    /// <exception cref="InvalidDataException">The result is a failure.</exception>
    private static void Check(int result, string operation)
    {
        if (result < 0)
        {
            throw new InvalidDataException($"{operation} (0x{result:X8}).") { HResult = result };
        }
    }

    /// <summary>Gives the decoder the byte stream built for the picture.</summary>
    /// <param name="time">When the picture is shown, in seconds.</param>
    /// <param name="duration">How long the picture is shown, in seconds, or 0.</param>
    /// <returns>The HRESULT of giving the picture to the decoder.</returns>
    /// <exception cref="InvalidDataException">Windows could not make the sample to give.</exception>
    private int Submit(double time, double duration)
    {
        var data = _stream.WrittenSpan;
        void* buffer;
        Check(NativeMethods.MediaFoundationCreateMemoryBuffer((uint)data.Length, &buffer), "Windows could not make a buffer for a picture");
        using ComHandle bufferHandle = new(buffer);
        byte* target;
        Check(Com.LockBuffer(buffer, &target, null), "Windows could not lock the buffer for a picture");
        data.CopyTo(new(target, data.Length));
        Com.UnlockBuffer(buffer);
        Com.SetLength(buffer, (uint)data.Length);
        void* sample;
        Check(NativeMethods.MediaFoundationCreateSample(&sample), "Windows could not make a sample for a picture");
        using ComHandle sampleHandle = new(sample);
        Check(Com.AddBuffer(sample, buffer), "Windows could not fill a sample with a picture");
        Com.SetTimes(sample, (long)(time * TicksPerSecond), (long)(duration * TicksPerSecond));
        return _transform.Input(sample);
    }

    /// <summary>Collects every picture the decoder has ready.</summary>
    /// <param name="output">Receives the pictures.</param>
    /// <exception cref="InvalidDataException">The decoder failed.</exception>
    private void Drain(List<VideoFrame> output)
    {
        while (true)
        {
            // The output sample is read again on each turn because a stream change replaces it.
            Com.SetLength(_outputBuffer.Pointer, 0);
            var buffer = new OutputDataBuffer(_outputSample);
            var result = _transform.Output(ref buffer);
            buffer.ReleaseEvents();
            if (result == VideoTransform.NeedMoreInput)
            {
                return;
            }

            if (result == VideoTransform.StreamChange)
            {
                if (!_transform.ChooseOutput())
                {
                    throw new InvalidDataException("Windows changed the pictures it gives to a form that cannot be read.");
                }

                MakeOutput(_transform, out var newBuffer, out var newSample);
                _outputSample.Dispose();
                _outputBuffer.Dispose();
                _outputBuffer = newBuffer;
                _outputSample = newSample;
                continue;
            }

            Check(result, "Windows could not decode a picture");
            output.Add(ReadPicture(_outputSample.Pointer));
        }
    }

    /// <summary>Copies the picture the decoder just filled into planes.</summary>
    /// <param name="sample">The output sample the decoder filled.</param>
    /// <returns>The picture.</returns>
    /// <exception cref="InvalidDataException">The picture cannot be read.</exception>
    private VideoFrame ReadPicture(void* sample)
    {
        void* contiguous;
        Check(Com.ConvertToContiguous(sample, &contiguous), "Windows gave a picture that cannot be read");
        using ComHandle contiguousHandle = new(contiguous);
        byte* data;
        uint length;
        Check(Com.LockBuffer(contiguous, &data, &length), "Windows gave a picture that cannot be locked");

        try
        {
            var frame = RentFrame(Width, Height, Com.GetTime(sample) / TicksPerSecond);
            Nv12Planes.Copy(new(data, (int)length), _transform.OutputStride, _transform.OutputHeight, frame);
            return frame;
        }
        finally
        {
            Com.UnlockBuffer(contiguous);
        }
    }
}
