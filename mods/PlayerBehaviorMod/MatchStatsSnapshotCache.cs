using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace PlayerBehaviorMod
{
    /// <summary>
    /// 轻量级单局统计本地断点缓存（纯文本行格式，零外部序列化依赖、符合 HybridCLR IO 红线）。
    ///
    /// <para>
    /// 用途：玩家崩溃或重启客户端后重连回同一对局（相同 matchKey）时，
    /// 配合服务端 SyncRoomS2C 的 Hero.Cond 一起恢复断线前已记录的收到转账、有效伤害与倒地次数。
    /// 仅保留最近 1 局，体积通常不足 400 字节。
    /// </para>
    /// </summary>
    internal static class MatchStatsSnapshotCache
    {
        private const string HeaderPrefix = "MATCH|";

        /// <summary>
        /// 构造唯一对局标识：<c>RoomId:StartTime</c>。
        /// 优先取服务端 protobuf <c>RoomInfo.info.StartTime</c>（<c>RoomInfo.StartTime</c> 仅观战逻辑赋值，普通对局恒为 0），
        /// 仅当存在可靠开局时间戳时允许读写断线重连缓存，防止同房间再来一局误继承上一把数据。
        /// </summary>
        public static string BuildMatchKey(
            long roomId,
            long protoStartTime,
            long fallbackStartTime,
            long choiceStartTime,
            out bool hasReliableStartTime)
        {
            long start = protoStartTime > 0
                ? protoStartTime
                : (fallbackStartTime > 0 ? fallbackStartTime : (choiceStartTime > 0 ? choiceStartTime : 0));
            hasReliableStartTime = roomId != 0 && start > 0;
            return roomId.ToString(CultureInfo.InvariantCulture) + ":" + start.ToString(CultureInfo.InvariantCulture);
        }

        public static string Serialize(string matchKey, IReadOnlyList<PlayerMatchStats> items)
        {
            if (string.IsNullOrEmpty(matchKey)) return string.Empty;
            var sb = new StringBuilder(256);
            sb.Append(HeaderPrefix).Append(SanitizeField(matchKey)).Append('\n');
            if (items != null)
            {
                for (int i = 0; i < items.Count; i++)
                {
                    PlayerMatchStats st = items[i];
                    if (st.PlayerId == 0) continue;
                    sb.Append(st.PlayerId.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(st.EffectiveDamage.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(st.RawDamage.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(st.TotalGoldEarned.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(st.TransferGoldSent.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(st.TransferGoldReceived.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(st.MonstersKilled.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(st.TimesKnockedDown.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(st.CardsPlayed.ToString(CultureInfo.InvariantCulture)).Append(',')
                      .Append(st.StepsWalked.ToString(CultureInfo.InvariantCulture)).Append('\n');
                }
            }
            return sb.ToString();
        }

        public static bool TryDeserialize(string text, string expectedMatchKey, out List<PlayerMatchStats> items)
        {
            items = null;
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(expectedMatchKey)) return false;

            string expectedHeader = HeaderPrefix + SanitizeField(expectedMatchKey);
            string[] lines = text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            if (lines.Length == 0 || !string.Equals(lines[0], expectedHeader, StringComparison.Ordinal))
            {
                return false;
            }

            var result = new List<PlayerMatchStats>(Math.Max(4, lines.Length - 1));
            for (int i = 1; i < lines.Length; i++)
            {
                string[] parts = lines[i].Split(',');
                if (parts.Length < 8) continue;
                if (!long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long pid) || pid == 0)
                    continue;
                if (!int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int effDmg)) continue;
                if (!int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out int rawDmg)) continue;
                if (!int.TryParse(parts[3], NumberStyles.Integer, CultureInfo.InvariantCulture, out int gold)) continue;
                if (!int.TryParse(parts[4], NumberStyles.Integer, CultureInfo.InvariantCulture, out int sent)) continue;
                if (!int.TryParse(parts[5], NumberStyles.Integer, CultureInfo.InvariantCulture, out int recv)) continue;
                if (!int.TryParse(parts[6], NumberStyles.Integer, CultureInfo.InvariantCulture, out int kills)) continue;
                if (!int.TryParse(parts[7], NumberStyles.Integer, CultureInfo.InvariantCulture, out int deaths)) continue;
                int cardsPlayed = 0;
                int stepsWalked = 0;
                if (parts.Length >= 9 && int.TryParse(parts[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedCards))
                {
                    cardsPlayed = Math.Max(0, parsedCards);
                }
                if (parts.Length >= 10 && int.TryParse(parts[9], NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsedSteps))
                {
                    stepsWalked = Math.Max(0, parsedSteps);
                }

                result.Add(new PlayerMatchStats(
                    pid,
                    Math.Max(0, effDmg),
                    Math.Max(0, rawDmg),
                    Math.Max(0, gold),
                    Math.Max(0, sent),
                    Math.Max(0, recv),
                    Math.Max(0, kills),
                    Math.Max(0, deaths),
                    cardsPlayed,
                    stepsWalked));
            }

            items = result;
            return true;
        }

        public static void TrySave(string filePath, string matchKey, IReadOnlyList<PlayerMatchStats> items)
        {
            if (string.IsNullOrEmpty(filePath) || string.IsNullOrEmpty(matchKey)) return;
            try
            {
                string dir = Path.GetDirectoryName(filePath);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                {
                    Directory.CreateDirectory(dir);
                }
                string content = Serialize(matchKey, items);
                File.WriteAllText(filePath, content, Encoding.UTF8);
            }
            catch { }
        }

        public static bool TryLoad(string filePath, string expectedMatchKey, out List<PlayerMatchStats> items)
        {
            items = null;
            if (string.IsNullOrEmpty(filePath) || string.IsNullOrEmpty(expectedMatchKey)) return false;
            try
            {
                if (!File.Exists(filePath)) return false;
                string content = File.ReadAllText(filePath, Encoding.UTF8);
                return TryDeserialize(content, expectedMatchKey, out items);
            }
            catch
            {
                return false;
            }
        }

        public static void TryDelete(string filePath)
        {
            if (string.IsNullOrEmpty(filePath)) return;
            try
            {
                if (File.Exists(filePath))
                {
                    File.Delete(filePath);
                }
            }
            catch { }
        }

        private static string SanitizeField(string s)
        {
            return s.Replace('\r', '_').Replace('\n', '_');
        }
    }
}
