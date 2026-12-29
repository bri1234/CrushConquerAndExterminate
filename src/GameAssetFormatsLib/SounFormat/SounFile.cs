/*
Copyright (C) 2026 Torsten Brischalle
Author: Torsten Brischalle
SPDX-License-Identifier: GPL-3.0-only

This program is free software: you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation, either version 3 of the License, or
(at your option) any later version.

This program is distributed in the hope that it will be useful,
but WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE. See the
GNU General Public License for more details.

You should have received a copy of the GNU General Public License
along with this program. If not, see <http://www.gnu.org/licenses/>.
*/

using GameAssetFormatsLib.ContainerFormat;
using GameAssetFormatsLib.Helper;

namespace GameAssetFormatsLib.SounFormat;

/// <summary>
/// Represents one RIFF/WAVE file stored in a SOUN container slot.
/// </summary>
public sealed class SounFile
{
    private const uint RiffId = 0x46464952;
    private const uint WaveId = 0x45564157;
    private const uint FormatChunkId = 0x20746D66;
    private const uint DataChunkId = 0x61746164;
    private const int RiffHeaderSize = 12;
    private const int ChunkHeaderSize = 8;
    private const int MinimumFormatSize = 14;

    private byte[] _waveData = [];
    private int _audioDataOffset;
    private int _audioDataLength;

    /// <summary>
    /// Gets the SOUN slot identifier, or -1 when the data was read directly.
    /// </summary>
    public int SoundId { get; private set; } = -1;

    /// <summary>
    /// Gets the complete RIFF/WAVE file.
    /// </summary>
    public ReadOnlyMemory<byte> WaveData => _waveData;

    /// <summary>
    /// Gets the bytes stored in the first non-empty <c>data</c> chunk.
    /// </summary>
    public ReadOnlyMemory<byte> AudioData => new(_waveData, _audioDataOffset, _audioDataLength);

    /// <summary>
    /// Gets the WAVE format identifier. A value of 1 denotes PCM.
    /// </summary>
    public ushort AudioFormat
    {
        get; private set;
    }

    /// <summary>
    /// Gets the number of audio channels.
    /// </summary>
    public ushort ChannelCount
    {
        get; private set;
    }

    /// <summary>
    /// Gets the sample rate in hertz.
    /// </summary>
    public uint SampleRate
    {
        get; private set;
    }

    /// <summary>
    /// Gets the average number of audio bytes per second.
    /// </summary>
    public uint ByteRate
    {
        get; private set;
    }

    /// <summary>
    /// Gets the size of one interleaved sample frame in bytes.
    /// </summary>
    public ushort BlockAlign
    {
        get; private set;
    }

    /// <summary>
    /// Gets the number of bits per sample, or zero when the format chunk does not store it.
    /// </summary>
    public ushort BitsPerSample
    {
        get; private set;
    }

    /// <summary>
    /// Gets whether the WAVE file contains uncompressed PCM audio.
    /// </summary>
    public bool IsPcm => AudioFormat == 1;

    /// <summary>
    /// Gets the number of interleaved sample frames.
    /// </summary>
    public int SampleFrameCount => BlockAlign == 0 ? 0 : _audioDataLength / BlockAlign;

    /// <summary>
    /// Gets the audio duration calculated from the data size and byte rate.
    /// </summary>
    public TimeSpan Duration => ByteRate == 0 ? TimeSpan.Zero : TimeSpan.FromSeconds((double)_audioDataLength / ByteRate);

    /// <summary>
    /// Reads a RIFF/WAVE file from raw SOUN entry data.
    /// </summary>
    public void Read(byte[] fileData)
    {
        ArgumentNullException.ThrowIfNull(fileData);

        Reset();

        if (fileData.Length < RiffHeaderSize || fileData.ReadUInt32LE(0) != RiffId || fileData.ReadUInt32LE(8) != WaveId)
        {
            throw new InvalidDataException("The SOUN entry is not a RIFF/WAVE file.");
        }

        long waveDataLengthValue = (long)fileData.ReadUInt32LE(4) + 2 * sizeof(uint);
        if (waveDataLengthValue < RiffHeaderSize || waveDataLengthValue > fileData.Length)
        {
            throw new InvalidDataException($"Invalid SOUN RIFF size: {waveDataLengthValue}.");
        }

        int waveDataLength = (int)waveDataLengthValue;
        int formatPosition = -1;
        int formatSize = 0;
        int audioDataOffset = -1;
        int audioDataLength = 0;
        int position = RiffHeaderSize;

        while (position < waveDataLength)
        {
            if (position > waveDataLength - ChunkHeaderSize)
            {
                throw new InvalidDataException("The SOUN RIFF file ends in an incomplete chunk header.");
            }

            uint chunkId = fileData.ReadUInt32LE(position);
            uint chunkSizeValue = fileData.ReadUInt32LE(position + sizeof(uint));
            int chunkDataPosition = position + ChunkHeaderSize;
            long chunkEndPositionValue = (long)chunkDataPosition + chunkSizeValue;
            long nextChunkPositionValue = chunkEndPositionValue + (chunkSizeValue & 1);
            if (chunkEndPositionValue > waveDataLength || nextChunkPositionValue > waveDataLength)
            {
                throw new InvalidDataException("A SOUN RIFF chunk exceeds the declared RIFF size.");
            }

            int chunkSize = (int)chunkSizeValue;
            if (chunkId == FormatChunkId && formatPosition < 0)
            {
                if (chunkSize < MinimumFormatSize)
                {
                    throw new InvalidDataException($"The SOUN format chunk is too small: {chunkSize}.");
                }

                formatPosition = chunkDataPosition;
                formatSize = chunkSize;
            }
            else if (chunkId == DataChunkId && audioDataOffset < 0 && chunkSize > 0)
            {
                audioDataOffset = chunkDataPosition;
                audioDataLength = chunkSize;
            }

            position = (int)nextChunkPositionValue;
        }

        if (formatPosition < 0)
        {
            throw new InvalidDataException("The SOUN RIFF file contains no format chunk.");
        }

        if (audioDataOffset < 0)
        {
            throw new InvalidDataException("The SOUN RIFF file contains no non-empty data chunk.");
        }

        AudioFormat = fileData.ReadUInt16LE(formatPosition);
        ChannelCount = fileData.ReadUInt16LE(formatPosition + 2);
        SampleRate = fileData.ReadUInt32LE(formatPosition + 4);
        ByteRate = fileData.ReadUInt32LE(formatPosition + 8);
        BlockAlign = fileData.ReadUInt16LE(formatPosition + 12);
        BitsPerSample = formatSize >= 16 ? fileData.ReadUInt16LE(formatPosition + 14) : (ushort)0;

        _waveData = fileData[..waveDataLength];
        _audioDataOffset = audioDataOffset;
        _audioDataLength = audioDataLength;
    }

    /// <summary>
    /// Loads one sound by its SOUN slot identifier.
    /// </summary>
    public static SounFile ReadFromContainer(string fileName, int soundId)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(soundId);

        var container = new Container();
        container.ReadContainerFile(fileName);

        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(item => item.Type == "SOUN");
        ContainerEntry? entry = entryList?.Entries.FirstOrDefault(item => item.Index == soundId);
        if (entry is null)
        {
            throw new InvalidDataException($"No SOUN entry with identifier {soundId} was found in container {fileName}.");
        }

        return ReadContainerEntry(entry);
    }

    /// <summary>
    /// Loads all available sounds from a compressed asset container.
    /// </summary>
    public static IReadOnlyList<SounFile> ReadAllFromContainer(string fileName)
    {
        var container = new Container();
        container.ReadContainerFile(fileName);

        ContainerEntryList? entryList = container.EntryLists.FirstOrDefault(item => item.Type == "SOUN");
        if (entryList is null)
        {
            return Array.Empty<SounFile>();
        }

        var files = new List<SounFile>();
        foreach (ContainerEntry entry in entryList.Entries.OrderBy(item => item.Index))
        {
            files.Add(ReadContainerEntry(entry));
        }

        return files.AsReadOnly();
    }

    /// <summary>
    /// Parses a SOUN container entry and assigns its sound identifier.
    /// </summary>
    /// <param name="entry">The container entry to parse.</param>
    /// <returns>The parsed sound file.</returns>
    private static SounFile ReadContainerEntry(ContainerEntry entry)
    {
        var file = new SounFile();

        file.Read(entry.Data);
        file.SoundId = entry.Index;
        return file;
    }

    /// <summary>
    /// Resets all parsed sound fields to their initial values.
    /// </summary>
    private void Reset()
    {
        _waveData = [];
        _audioDataOffset = 0;
        _audioDataLength = 0;
        SoundId = -1;
        AudioFormat = 0;
        ChannelCount = 0;
        SampleRate = 0;
        ByteRate = 0;
        BlockAlign = 0;
        BitsPerSample = 0;
    }
}
