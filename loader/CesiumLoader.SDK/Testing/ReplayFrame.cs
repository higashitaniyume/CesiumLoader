using System;

namespace CesiumLoader.SDK.Testing
{
    /// <summary>单条吉星派对回放协议帧（大端格式：<c>[cmdId:int16 BE][payloadLen:int32 BE][payload]</c>）。</summary>
    public readonly struct ReplayFrame
    {
        public ReplayFrame(int commandId, byte[] payload)
        {
            CommandId = commandId;
            Payload = payload ?? Array.Empty<byte>();
        }

        /// <summary>协议命令号（见 <see cref="CesiumLoader.SDK.Gameplay.GameCommands"/>）。</summary>
        public int CommandId { get; }

        /// <summary>Protobuf 原始负载字节。</summary>
        public byte[] Payload { get; }
    }
}
