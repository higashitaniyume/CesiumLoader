using System;

namespace FontMod
{
    /// <summary>Repack a TTC face as an independent SFNT, including the head checksum adjustment.</summary>
    internal static class TtcFace
    {
        private const uint Collection = 0x74746366; // ttcf
        private const uint OpenType = 0x4f54544f; // OTTO
        private const uint Head = 0x68656164;
        private const uint ChecksumTarget = 0xb1b0afba;

        internal static string FontExtension(uint signature)
        {
            switch (signature)
            {
                case Collection: return ".ttc";
                case OpenType: return ".otf";
                case 0x00010000:
                case 0x74727565: // true
                case 0x74797031: // typ1
                    return ".ttf";
                default: return null;
            }
        }

        internal static bool TryExtract(byte[] collection, int faceIndex, out byte[] face, out string extension)
        {
            face = null;
            extension = null;
            if (collection.Length < 12 || ReadUInt32(collection, 0) != Collection || faceIndex < 0)
                return false;
            uint faceCount = ReadUInt32(collection, 8);
            if (faceCount > (collection.Length - 12) / 4 || faceIndex >= faceCount)
                return false;
            uint directoryOffset = ReadUInt32(collection, 12 + faceIndex * 4);
            if (directoryOffset > collection.Length - 12) return false;

            int directory = (int)directoryOffset;
            uint format = ReadUInt32(collection, directory);
            string kind = FontExtension(format);
            if (kind == null || kind == ".ttc") return false;
            int tableCount = (collection[directory + 4] << 8) | collection[directory + 5];
            if (tableCount == 0 || tableCount > 4095 || tableCount > (collection.Length - directory - 12) / 16)
                return false;

            int directorySize = 12 + tableCount * 16;
            long outputSize = directorySize;
            for (int table = 0; table < tableCount; table++)
            {
                int entry = directory + 12 + table * 16;
                uint offset = ReadUInt32(collection, entry + 8);
                uint length = ReadUInt32(collection, entry + 12);
                if (offset > collection.Length || length > collection.Length - offset) return false;
                outputSize += (length + 3L) & ~3L;
            }
            if (outputSize > int.MaxValue || outputSize > collection.Length + tableCount * 3L)
                return false;

            var result = new byte[(int)outputSize];
            Buffer.BlockCopy(collection, directory, result, 0, directorySize);
            int outputOffset = directorySize;
            int head = -1;
            for (int table = 0; table < tableCount; table++)
            {
                int outputEntry = 12 + table * 16;
                int sourceEntry = directory + outputEntry;
                int offset = (int)ReadUInt32(collection, sourceEntry + 8);
                int length = (int)ReadUInt32(collection, sourceEntry + 12);
                int alignedLength = (int)((length + 3L) & ~3L);
                Buffer.BlockCopy(collection, offset, result, outputOffset, length);
                if (ReadUInt32(result, outputEntry) == Head)
                {
                    if (length < 12 || head >= 0) return false;
                    head = outputOffset;
                    WriteUInt32(result, head + 8, 0);
                }

                WriteUInt32(result, outputEntry + 4, Checksum(result, outputOffset, alignedLength));
                WriteUInt32(result, outputEntry + 8, (uint)outputOffset);
                outputOffset += alignedLength;
            }
            if (head < 0) return false;

            WriteUInt32(result, head + 8, unchecked(ChecksumTarget - Checksum(result, 0, result.Length)));
            face = result;
            extension = kind;
            return true;
        }

        internal static uint ReadUInt32(byte[] bytes, int offset) =>
            ((uint)bytes[offset] << 24) | ((uint)bytes[offset + 1] << 16) |
            ((uint)bytes[offset + 2] << 8) | bytes[offset + 3];

        internal static uint Checksum(byte[] bytes, int offset, int length)
        {
            uint sum = 0;
            for (int i = offset; i < offset + length; i += 4)
                sum = unchecked(sum + ReadUInt32(bytes, i));
            return sum;
        }

        private static void WriteUInt32(byte[] bytes, int offset, uint value)
        {
            bytes[offset] = unchecked((byte)(value >> 24));
            bytes[offset + 1] = unchecked((byte)(value >> 16));
            bytes[offset + 2] = unchecked((byte)(value >> 8));
            bytes[offset + 3] = unchecked((byte)value);
        }
    }
}
