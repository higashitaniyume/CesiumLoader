using System;
using System.Collections.Generic;
using System.Globalization;

namespace AutoThanksMod
{
    internal enum LikeSkipReason
    {
        None = 0,
        MatchSkipped = 1,
        MutedInBattle = 2,
        ConfigExcluded = 3,
        OfflineBeforeEnd = 4
    }

    // Pure decision logic for skipping automatic settlement likes.
    // Keeps per-match manual skips separate from persistent config exclusions.
    internal sealed class LikeExclusionPolicy
    {
        private static readonly char[] Separators =
            new[] { ',', '\uFF0C', ';', '\uFF1B', '\u3001', ' ', '\t', '\r', '\n' };

        private readonly HashSet<long> _matchSkipped = new HashSet<long>();
        private readonly HashSet<long> _configExcluded = new HashSet<long>();

        internal int MatchSkipCount { get { return _matchSkipped.Count; } }
        internal int ConfigExcludedCount { get { return _configExcluded.Count; } }

        internal void SetConfigExcluded(string rawIds)
        {
            _configExcluded.Clear();
            if (string.IsNullOrWhiteSpace(rawIds)) return;
            string[] parts = rawIds.Split(Separators, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < parts.Length; i++)
            {
                long id;
                if (long.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out id) && id > 0)
                    _configExcluded.Add(id);
            }
        }

        internal bool ToggleMatchSkip(long playerId)
        {
            if (playerId <= 0) return false;
            if (_matchSkipped.Contains(playerId))
            {
                _matchSkipped.Remove(playerId);
                return false;
            }
            _matchSkipped.Add(playerId);
            return true;
        }

        internal void SetMatchSkip(long playerId, bool skip)
        {
            if (playerId <= 0) return;
            if (skip) _matchSkipped.Add(playerId);
            else _matchSkipped.Remove(playerId);
        }

        internal bool IsMatchSkipped(long playerId)
        {
            return playerId > 0 && _matchSkipped.Contains(playerId);
        }

        internal bool IsConfigExcluded(long playerId)
        {
            return playerId > 0 && _configExcluded.Contains(playerId);
        }

        internal LikeSkipReason GetSkipReason(
            long playerId,
            bool isMutedInBattle,
            bool skipMutedPlayers,
            bool isOffline = false,
            bool skipOfflinePlayers = false)
        {
            if (playerId <= 0) return LikeSkipReason.None;
            if (_configExcluded.Contains(playerId)) return LikeSkipReason.ConfigExcluded;
            if (_matchSkipped.Contains(playerId)) return LikeSkipReason.MatchSkipped;
            if (skipMutedPlayers && isMutedInBattle) return LikeSkipReason.MutedInBattle;
            if (skipOfflinePlayers && isOffline) return LikeSkipReason.OfflineBeforeEnd;
            return LikeSkipReason.None;
        }

        internal bool ShouldSkip(
            long playerId,
            bool isMutedInBattle,
            bool skipMutedPlayers,
            bool isOffline = false,
            bool skipOfflinePlayers = false)
        {
            return GetSkipReason(playerId, isMutedInBattle, skipMutedPlayers, isOffline, skipOfflinePlayers) != LikeSkipReason.None;
        }

        internal void ResetMatchSkips()
        {
            _matchSkipped.Clear();
        }
    }
}
