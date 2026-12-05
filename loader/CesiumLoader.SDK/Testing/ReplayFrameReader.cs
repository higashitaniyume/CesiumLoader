using System;
using System.Collections.Generic;
using System.IO;
using Google.Protobuf;

namespace CesiumLoader.SDK.Testing
{
    /// <summary>
    /// 吉星派对回放文件编解码器（纯内存字节偏移读写，零 <c>FileStream</c>/<c>BinaryReader</c> 依赖，兼容 HybridCLR 与桌面单测）。
    ///
    /// 帧格式: 反复出现的 <c>[cmdId:int16 BE][payloadLen:int32 BE][payload]</c>，无全局文件头。
    /// </summary>
    public static class ReplayFrameReader
    {
        /// <summary>单帧负载上限（64 MB，与 AstralParty.Toys 口径一致）。</summary>
        public const int MaxFramePayloadBytes = 64 * 1024 * 1024;

        /// <summary>从原始回放字节流解析全部协议帧。</summary>
        public static List<ReplayFrame> ReadFrames(byte[] replayBytes)
        {
            var frames = new List<ReplayFrame>();
            if (replayBytes == null || replayBytes.Length == 0) return frames;

            int pos = 0;
            int total = replayBytes.Length;
            while (pos + 6 <= total)
            {
                int cmdId = (short)((replayBytes[pos] << 8) | replayBytes[pos + 1]);
                int len = (replayBytes[pos + 2] << 24)
                        | (replayBytes[pos + 3] << 16)
                        | (replayBytes[pos + 4] << 8)
                        | replayBytes[pos + 5];
                pos += 6;

                if (len < 0 || len > MaxFramePayloadBytes || pos + len > total)
                    throw new InvalidDataException($"非法回放帧头: cmdId={cmdId}, payloadLen={len}, offset={pos - 6}, total={total}");

                var payload = new byte[len];
                if (len > 0) Buffer.BlockCopy(replayBytes, pos, payload, 0, len);
                pos += len;

                frames.Add(new ReplayFrame(cmdId, payload));
            }

            return frames;
        }

        /// <summary>从回放文件读取并解析全部协议帧。</summary>
        public static List<ReplayFrame> ReadFramesFromFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
                throw new FileNotFoundException("回放文件不存在", path);
            return ReadFrames(File.ReadAllBytes(path));
        }

        /// <summary>将单条 Protobuf 消息编码为回放帧字节（方便单元测试构造合成回放）。</summary>
        public static byte[] EncodeFrame(int commandId, IMessage message)
        {
            byte[] payload = message != null ? message.ToByteArray() : Array.Empty<byte>();
            return EncodeFrame(commandId, payload);
        }

        /// <summary>将单条原始字节负载编码为回放帧字节。</summary>
        public static byte[] EncodeFrame(int commandId, byte[] payload)
        {
            payload = payload ?? Array.Empty<byte>();
            var buf = new byte[6 + payload.Length];
            buf[0] = (byte)((commandId >> 8) & 0xFF);
            buf[1] = (byte)(commandId & 0xFF);
            int len = payload.Length;
            buf[2] = (byte)((len >> 24) & 0xFF);
            buf[3] = (byte)((len >> 16) & 0xFF);
            buf[4] = (byte)((len >> 8) & 0xFF);
            buf[5] = (byte)(len & 0xFF);
            if (len > 0) Buffer.BlockCopy(payload, 0, buf, 6, len);
            return buf;
        }

        /// <summary>将多条帧拼接成完整回放字节流。</summary>
        public static byte[] EncodeFrames(IEnumerable<ReplayFrame> frames)
        {
            if (frames == null) return Array.Empty<byte>();
            var chunks = new List<byte[]>();
            int total = 0;
            foreach (var f in frames)
            {
                byte[] chunk = EncodeFrame(f.CommandId, f.Payload);
                chunks.Add(chunk);
                total += chunk.Length;
            }
            var result = new byte[total];
            int offset = 0;
            for (int i = 0; i < chunks.Count; i++)
            {
                Buffer.BlockCopy(chunks[i], 0, result, offset, chunks[i].Length);
                offset += chunks[i].Length;
            }
            return result;
        }
    }
}
