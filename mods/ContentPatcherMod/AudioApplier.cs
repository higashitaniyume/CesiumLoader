using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Audio;
using CesiumLoader.SDK.Logging;
using CesiumLoader.SDK.Mods;

namespace ContentPatcherMod
{
    /// <summary>
    /// 负责处理 Audio:&lt;ConfigIdOrEventName&gt; 的音频替换/静音：
    /// 同时挂载 SDK AudioService 规则（覆盖 UI 声音与 BGM）以及 AssetGateway（覆盖战斗技能/语音 SendEvent / PostEvent）。
    /// </summary>
    internal sealed class AudioApplier : IDisposable
    {
        private sealed class AudioBinding
        {
            public int ConfigId;
            public string EventName;
            public AudioChannel Channel;
            public float Volume;
            public bool Loop;
            public object Clip;
            public bool MuteOnly;
            public Dictionary<string, string> RuntimeWhen;
            public AudioReplacementRule RegisteredRule;
        }

        private readonly Dictionary<int, List<AudioBinding>> _byConfigId = new Dictionary<int, List<AudioBinding>>();
        private readonly Dictionary<string, List<AudioBinding>> _byName = new Dictionary<string, List<AudioBinding>>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<uint, List<AudioBinding>> _byWwiseHash = new Dictionary<uint, List<AudioBinding>>();
        private readonly List<AudioReplacementRule> _registeredRules = new List<AudioReplacementRule>();
        private readonly Dictionary<string, object> _clipCache = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private readonly ModLogger _log;
        private readonly Func<BattleRuntimeContext> _battleContextProvider;
        private IDisposable _gatewaySub;
        private readonly PackBgmPlayer _bgm;
        private int _ruleCount;

        public AudioApplier(ModLogger log, Func<BattleRuntimeContext> battleContextProvider = null)
        {
            _log = log;
            _battleContextProvider = battleContextProvider;
            _bgm = new PackBgmPlayer(log, _clipCache);
        }

        public void Install(IList<PlannedPatch> plan)
        {
            Dispose();

            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                if (!string.Equals(p.Action, "Load", StringComparison.OrdinalIgnoreCase)) continue;
                if (string.IsNullOrWhiteSpace(p.Target) || !p.Target.StartsWith("Audio:", StringComparison.OrdinalIgnoreCase))
                    continue;

                string key = p.Target.Substring("Audio:".Length).Trim();
                if (key.Length == 0) continue;

                var channel = ParseChannel(p.Entry.Channel);
                object clip = null;
                string physicalPath = null;
                bool mute = (p.Entry != null && p.Entry.Mute) || string.IsNullOrEmpty(p.FromFile);
                if (!mute)
                {
                    physicalPath = p.Pack.Source.TryGetPhysicalPath(p.FromFile);
                    string clipKey = p.Pack.Manifest.Id + "\n" + channel + "\n" + p.FromFile;
                    if (!_clipCache.TryGetValue(clipKey, out clip))
                    {
                        try
                        {
                            if (!string.IsNullOrEmpty(physicalPath))
                            {
                                clip = AudioService.LoadAudioFile(physicalPath, channel);
                            }
                            else
                            {
                                byte[] wavBytes = p.Pack.Source.ReadBytes(p.FromFile);
                                clip = AudioService.LoadWav(wavBytes, p.Pack.Manifest.Id + "_" + key);
                            }
                            if (clip != null) _clipCache[clipKey] = clip;
                        }
                        catch (Exception ex)
                        {
                            _log.Warn($"加载自定义音频失败 ({p.FromFile}): {ex.Message}");
                            continue;
                        }
                    }
                    if (clip == null) continue;

                    var stateMap = ResolveStateFileMap(p, physicalPath);
                    if (stateMap != null && stateMap.Count > 0)
                    {
                        _bgm.RegisterStates(clip, stateMap);
                    }
                }

                float volume = p.Entry.Volume > 0f ? p.Entry.Volume : 1.0f;

                var binding = new AudioBinding
                {
                    Channel = channel,
                    Volume = volume,
                    Loop = p.Entry.Loop,
                    Clip = clip,
                    MuteOnly = mute,
                    RuntimeWhen = p.RuntimeWhen
                };

                if (int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int cfgId) && cfgId > 0)
                {
                    binding.ConfigId = cfgId;
                    AddBinding(_byConfigId, cfgId, binding);
                }
                else
                {
                    binding.EventName = key;
                    AddBinding(_byName, key, binding);
                    uint hash = AssetGateway.ComputeWwiseEventHash(key);
                    if (hash != 0u) AddBinding(_byWwiseHash, hash, binding);
                }

                // 注册到 SDK AudioService（覆盖 FairyGUI Stage.playSoundCallback 与 BGM）
                AudioReplacementRule rule = binding.ConfigId > 0
                    ? (binding.MuteOnly
                        ? AudioReplacementRule.Mute(binding.ConfigId)
                        : AudioReplacementRule.ForConfigId(binding.ConfigId, binding.Clip, binding.Volume, binding.Channel))
                    : (binding.MuteOnly
                        ? AudioReplacementRule.MuteByName(binding.EventName)
                        : AudioReplacementRule.ForEventName(binding.EventName, binding.Clip, binding.Volume, binding.Channel));
                rule.Loop = binding.Loop;
                if (binding.RuntimeWhen != null && binding.RuntimeWhen.Count > 0)
                {
                    var capturedWhen = binding.RuntimeWhen;
                    rule.Condition = _ => MatchesRuntimeCondition(capturedWhen);
                }
                binding.RegisteredRule = rule;
                _registeredRules.Add(rule);
                _ruleCount++;
            }

            if (_ruleCount == 0) return;

            _bgm.Start();

            for (int i = 0; i < _registeredRules.Count; i++)
                AudioService.RegisterReplacement(_registeredRules[i]);
        }

        public void AttachGateway()
        {
            if (_gatewaySub != null || _ruleCount == 0) return;
            // 挂载 AssetGateway 拦截游戏直接调用 AudioManager.SendEvent / AkSoundEngine.PostEvent 的语音与技能音
            _gatewaySub = AssetGateway.AddAudioEventInterceptor(OnAudioGatewayEvent);
            _log.Info($"AudioApplier 就绪: {_ruleCount} 条音频规则");
        }

        private static void AddBinding<TKey>(Dictionary<TKey, List<AudioBinding>> map, TKey key, AudioBinding binding)
        {
            if (!map.TryGetValue(key, out var list))
            {
                list = new List<AudioBinding>();
                map[key] = list;
            }
            list.Add(binding);
        }

        private bool MatchesRuntimeCondition(Dictionary<string, string> runtimeWhen)
        {
            if (runtimeWhen == null || runtimeWhen.Count == 0) return true;
            var battle = _battleContextProvider != null ? _battleContextProvider() : BattleRuntimeContext.Inactive;
            return RuntimeConditionLogic.MatchesBattleContext(runtimeWhen, battle);
        }

        private AudioBinding FindMatchingBinding<TKey>(Dictionary<TKey, List<AudioBinding>> map, TKey key)
        {
            if (!map.TryGetValue(key, out var list) || list == null || list.Count == 0) return null;
            for (int i = list.Count - 1; i >= 0; i--)
            {
                var candidate = list[i];
                if (MatchesRuntimeCondition(candidate.RuntimeWhen))
                    return candidate;
            }
            return null;
        }

        private Dictionary<string, string> ResolveStateFileMap(PlannedPatch p, string basePhysicalPath)
        {
            Dictionary<string, string> result = null;

            // 1. 兼容与主曲目同目录的 <FromFile>.states.txt 旁车文件
            if (!string.IsNullOrEmpty(basePhysicalPath))
            {
                string sidecarPath = basePhysicalPath + ".states.txt";
                if (File.Exists(sidecarPath))
                {
                    try
                    {
                        var parsed = BgmStates.Parse(File.ReadAllText(sidecarPath));
                        string dir = Path.GetDirectoryName(basePhysicalPath);
                        foreach (var kv in parsed)
                        {
                            string candidate = Path.Combine(dir, kv.Value);
                            if (!File.Exists(candidate)) continue;
                            if (!AudioService.SupportsAudioFile(candidate, AudioChannel.Bgm))
                            {
                                _log.Warn($"当前音频后端不支持状态音频格式 ({kv.Value})，已跳过");
                                continue;
                            }
                            if (result == null) result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            result[kv.Key] = candidate;
                        }
                    }
                    catch (Exception ex)
                    {
                        _log.Warn($"读取 BGM 状态映射文件失败 ({Path.GetFileName(sidecarPath)}): {ex.Message}");
                    }
                }
            }

            // 2. 合并 content.json 中的声明式 States 字段（优先级高于旁车文件）
            if (p.ResolvedStates != null && p.ResolvedStates.Count > 0)
            {
                foreach (var kv in p.ResolvedStates)
                {
                    string candidate = p.Pack.Source.TryGetPhysicalPath(kv.Value);
                    if (string.IsNullOrEmpty(candidate))
                    {
                        _log.Warn($"BGM 状态音频文件不存在或路径非法 ({kv.Key} -> {kv.Value})，已跳过");
                        continue;
                    }
                    if (!AudioService.SupportsAudioFile(candidate, AudioChannel.Bgm))
                    {
                        _log.Warn($"当前音频后端不支持状态音频格式 ({kv.Value})，已跳过");
                        continue;
                    }
                    if (result == null) result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    result[kv.Key] = candidate;
                }
            }

            return result;
        }

        private bool OnAudioGatewayEvent(AudioEventContext ctx)
        {
            if (ctx == null) return false;
            // BGM 由 AudioEvents 监视状态机按循环与挂起/恢复语义接管，避免在这里被当作一次性音效拦截。
            if (ctx.ConfigId > 0 && (AudioEvents.IsBgmEvent(ctx.ConfigId) || AudioEvents.IsBgmStopEvent(ctx.ConfigId)))
                return false;

            AudioBinding binding = null;
            if (ctx.ConfigId > 0) binding = FindMatchingBinding(_byConfigId, ctx.ConfigId);
            if (binding == null && ctx.ConfigId > 0)
            {
                if (StaticConfigure.Audio?.EventDict != null && StaticConfigure.Audio.EventDict.TryGetValue(ctx.ConfigId, out var ev) && !string.IsNullOrEmpty(ev.EventName))
                    binding = FindMatchingBinding(_byName, ev.EventName);
            }
            if (binding == null && ctx.WwiseEventId != 0u)
                binding = FindMatchingBinding(_byWwiseHash, ctx.WwiseEventId);
            if (binding == null) return false;

            if (!binding.MuteOnly && binding.Clip != null)
                AudioService.PlayOneShot(binding.Clip, binding.Volume, binding.Channel);

            ctx.Handled = true;
            return true;
        }

        private static AudioChannel ParseChannel(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return AudioChannel.Sfx;
            if (Enum.TryParse<AudioChannel>(raw, true, out var ch)) return ch;
            return AudioChannel.Sfx;
        }

        public void Dispose()
        {
            if (ModHost.IsQuitting && _registeredRules.Count > 0 &&
                AudioService.IsBgmOverrideActive && !AudioService.IsBgmMuteOnly && AudioService.IsBgmPlaying)
            {
                AudioService.StopBgm(0f);
            }
            _bgm.Dispose();
            _gatewaySub?.Dispose();
            _gatewaySub = null;
            for (int i = 0; i < _registeredRules.Count; i++)
                AudioService.UnregisterReplacement(_registeredRules[i]);
            _registeredRules.Clear();
            _ruleCount = 0;
            _byConfigId.Clear();
            _byName.Clear();
            _byWwiseHash.Clear();
            _clipCache.Clear();
        }
    }
}
