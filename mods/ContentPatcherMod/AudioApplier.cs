using System;
using System.Collections.Generic;
using System.Globalization;
using CesiumLoader.ContentPatcher;
using CesiumLoader.SDK.Assets;
using CesiumLoader.SDK.Audio;
using CesiumLoader.SDK.Logging;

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
        }

        private readonly Dictionary<int, AudioBinding> _byConfigId = new Dictionary<int, AudioBinding>();
        private readonly Dictionary<string, AudioBinding> _byName = new Dictionary<string, AudioBinding>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<uint, AudioBinding> _byWwiseHash = new Dictionary<uint, AudioBinding>();
        private readonly List<int> _registeredConfigIds = new List<int>();
        private readonly List<string> _registeredEventNames = new List<string>();
        private readonly Dictionary<string, object> _clipCache = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        private readonly ModLogger _log;
        private IDisposable _gatewaySub;
        private readonly PackBgmPlayer _bgm;


        public AudioApplier(ModLogger log)
        {
            _log = log;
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

                object clip = null;
                bool mute = string.IsNullOrEmpty(p.FromFile);
                if (!mute)
                {
                    string clipKey = p.Pack.Manifest.Id + "\n" + p.FromFile;
                    if (!_clipCache.TryGetValue(clipKey, out clip))
                    {
                        try
                        {
                            string physicalPath = p.Pack.Source.TryGetPhysicalPath(p.FromFile);
                            if (!string.IsNullOrEmpty(physicalPath))
                            {
                                // Windows 原生后端只需要路径，避免登录时解码全部 PCM。
                                if (AudioService.Backend is NativeAudioBackend &&
                                    BgmStates.UsePath(physicalPath, p.Entry.Channel))
                                    clip = PackBgmPlayer.FileClip(physicalPath);
                                else if (BgmStates.IsMp3(physicalPath))
                                    _log.Warn("当前音频后端不支持 MP3: " + p.FromFile);
                                else
                                    clip = AudioService.LoadWav(physicalPath);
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
                }

                var channel = ParseChannel(p.Entry.Channel);
                float volume = p.Entry.Volume > 0f ? p.Entry.Volume : 1.0f;

                var binding = new AudioBinding
                {
                    Channel = channel,
                    Volume = volume,
                    Loop = p.Entry.Loop,
                    Clip = clip,
                    MuteOnly = mute
                };

                if (int.TryParse(key, NumberStyles.Integer, CultureInfo.InvariantCulture, out int cfgId) && cfgId > 0)
                {
                    binding.ConfigId = cfgId;
                    _byConfigId[cfgId] = binding;
                }
                else
                {
                    binding.EventName = key;
                    _byName[key] = binding;
                    uint hash = AssetGateway.ComputeWwiseEventHash(key);
                    if (hash != 0u) _byWwiseHash[hash] = binding;
                }
            }

            if (_byConfigId.Count == 0 && _byName.Count == 0) return;

            if (AudioService.Backend is NativeAudioBackend) _bgm.Start();

            // 注册到 SDK AudioService（覆盖 UI 音效与 BGM）
            foreach (var kv in _byConfigId)
            {
                var rule = kv.Value.MuteOnly
                    ? AudioReplacementRule.Mute(kv.Key)
                    : AudioReplacementRule.ForConfigId(kv.Key, kv.Value.Clip, kv.Value.Volume, kv.Value.Channel);
                rule.Loop = kv.Value.Loop;
                AudioService.RegisterReplacement(rule);
                _registeredConfigIds.Add(kv.Key);
            }
            foreach (var kv in _byName)
            {
                var rule = kv.Value.MuteOnly
                    ? AudioReplacementRule.MuteByName(kv.Key)
                    : AudioReplacementRule.ForEventName(kv.Key, kv.Value.Clip, kv.Value.Volume, kv.Value.Channel);
                rule.Loop = kv.Value.Loop;
                AudioService.RegisterReplacement(rule);
                _registeredEventNames.Add(kv.Key);
            }

        }

        public void Step() => _bgm.Step();

        public void AttachGateway()
        {
            if (_gatewaySub != null || (_byConfigId.Count == 0 && _byName.Count == 0)) return;
            // 挂载 AssetGateway 拦截游戏直接调用 AudioManager.SendEvent / AkSoundEngine.PostEvent 的语音与技能音
            _gatewaySub = AssetGateway.AddAudioEventInterceptor(OnAudioGatewayEvent);
            _log.Info($"AudioApplier 就绪: {_byConfigId.Count + _byName.Count} 条音频规则");
        }

        private bool OnAudioGatewayEvent(AudioEventContext ctx)
        {
            if (ctx == null) return false;
            // BGM 由 AudioEvents 监视状态机按循环与挂起/恢复语义接管，避免在这里被当作一次性音效拦截。
            if (ctx.ConfigId > 0 && (AudioEvents.IsBgmEvent(ctx.ConfigId) || AudioEvents.IsBgmStopEvent(ctx.ConfigId)))
                return false;

            AudioBinding binding = null;
            if (ctx.ConfigId > 0) _byConfigId.TryGetValue(ctx.ConfigId, out binding);
            if (binding == null && ctx.ConfigId > 0)
            {
                if (StaticConfigure.Audio?.EventDict != null && StaticConfigure.Audio.EventDict.TryGetValue(ctx.ConfigId, out var ev) && !string.IsNullOrEmpty(ev.EventName))
                    _byName.TryGetValue(ev.EventName, out binding);
            }
            if (binding == null && ctx.WwiseEventId != 0u)
                _byWwiseHash.TryGetValue(ctx.WwiseEventId, out binding);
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
            _bgm.Dispose();
            _gatewaySub?.Dispose();
            _gatewaySub = null;
            for (int i = 0; i < _registeredConfigIds.Count; i++)
                AudioService.UnregisterReplacement(_registeredConfigIds[i]);
            _registeredConfigIds.Clear();
            for (int i = 0; i < _registeredEventNames.Count; i++)
                AudioService.UnregisterReplacement(_registeredEventNames[i]);
            _registeredEventNames.Clear();
            _byConfigId.Clear();
            _byName.Clear();
            _byWwiseHash.Clear();
            _clipCache.Clear();
        }
    }
}
