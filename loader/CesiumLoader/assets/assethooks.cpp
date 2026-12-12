// assethooks.cpp - Windows 原生 AOT 资源边界拦截 (Wwise 音频 / CRIWARE 视频)
//
// 为什么在原生层挂 AOT 边界:
//   1. 游戏热更程序集 AstralParty.Runtime.dll 运行在 HybridCLR 解释器中,
//      无法从托管 mod 对 GameAssembly.dll 之外的原生函数做 P/Invoke;
//   2. 而 Wwise (AkSoundEngine.PostEvent) 与 CRIWARE (CriManaPlayerExtentionForAsset.SetAsset)
//      均位于 AOT 编译的 GameAssembly.dll 中, 每个方法都有固定的原生 methodPointer;
//   3. 通过 MinHook 拦截这些 AOT 出口, 并在命中拦截时经 il2cpp_runtime_invoke 回调
//      CesiumLoader.SDK.Assets.AssetGateway, 即可在 Windows 端零 IL 改写地拦截全游戏音效与 .usm 视频。

#include "assets/assethooks.h"

#include "platform/loader.h"

#include <MinHook.h>

#include <atomic>
#include <cstring>
#include <string>

namespace
{

cesium_safe::il2cpp_tbl g_t{};
bool g_t_ready = false;

void* g_sdk_sound_method = nullptr;
void* g_sdk_cri_method = nullptr;

// 重入保护: 托管侧转发/回放时避免递归进入原生 hook; 用 RAII 保证 IL2CPP 异常展开时也必减计数。
thread_local int tl_audio_depth = 0;
thread_local int tl_real_post_depth = 0;
thread_local int tl_cri_depth = 0;

struct DepthGuard
{
    int& depth;
    explicit DepthGuard(int& d) noexcept : depth(d) { ++depth; }
    ~DepthGuard() noexcept { --depth; }
    DepthGuard(const DepthGuard&) = delete;
    DepthGuard& operator=(const DepthGuard&) = delete;
};

// ---------- 1. AkSoundEngine.PostEvent(uint, GameObject) ----------

using Fn_PostEvent2 = uint32_t (*)(uint32_t event_id, void* game_obj, void* method_info);
Fn_PostEvent2 g_real_post2 = nullptr;
std::atomic<long> g_post2_hits{ 0 };

// ---------- 2. AkSoundEngine.PostEvent(uint, GameObject, uint, EventCallback, object) ----------

using Fn_PostEvent5 = uint32_t (*)(uint32_t event_id, void* game_obj, uint32_t flags, void* callback, void* cookie, void* method_info);
Fn_PostEvent5 g_real_post5 = nullptr;
std::atomic<long> g_post5_hits{ 0 };

// ---------- 3. AkSoundEngine.PostEvent(string, GameObject) ----------

using Fn_PostEventStr2 = uint32_t (*)(void* event_name, void* game_obj, void* method_info);
Fn_PostEventStr2 g_real_post_str2 = nullptr;
std::atomic<long> g_post_str2_hits{ 0 };

// ---------- 4. AkSoundEngine.PostEvent(string, GameObject, uint, EventCallback, object) ----------

using Fn_PostEventStr5 = uint32_t (*)(void* event_name, void* game_obj, uint32_t flags, void* callback, void* cookie, void* method_info);
Fn_PostEventStr5 g_real_post_str5 = nullptr;
std::atomic<long> g_post_str5_hits{ 0 };

// ---------- 5. CriManaPlayerExtentionForAsset.SetAsset(Player, CriManaUsmAsset, SetMode) ----------

using Fn_SetAsset = uintptr_t (*)(void* player, void* asset, int32_t set_mode, void* method_info);
Fn_SetAsset g_real_set_asset = nullptr;
std::atomic<long> g_set_asset_hits{ 0 };

std::atomic<bool> g_logged_sound_exc{ false };
std::atomic<bool> g_logged_cri_exc{ false };

bool unbox_bool(void* boxed)
{
    if (!boxed || !g_t.object_unbox) return false;
    void* p = g_t.object_unbox(boxed);
    return p && (*reinterpret_cast<uint8_t*>(p) != 0);
}

// Wwise 标准事件名哈希 (FNV-1 32-bit, 小写 ASCII)
uint32_t hash_wwise_name(void* il2cpp_str)
{
    if (!il2cpp_str || !g_t.string_chars) return 0u;
    const wchar_t* s = g_t.string_chars(il2cpp_str);
    if (!s || !*s) return 0u;
    uint32_t h = 2166136261u;
    for (; *s; ++s)
    {
        wchar_t ch = *s;
        if (ch >= L'A' && ch <= L'Z') ch = static_cast<wchar_t>(ch - L'A' + L'a');
        h = (h * 16777619u) ^ static_cast<uint32_t>(static_cast<uint8_t>(ch & 0xFF));
    }
    return h;
}

bool call_sdk_sound(uint32_t event_id, void* game_obj, uint32_t flags, void* callback, void* cookie)
{
    if (event_id == 0u || !g_t_ready || !g_sdk_sound_method || !g_t.runtime_invoke) return false;
    if (tl_real_post_depth > 0 || tl_audio_depth > 2) return false;
    DepthGuard guard(tl_audio_depth);
    bool handled = false;
    void* args[5] = { &event_id, game_obj, &flags, callback, cookie };
    void* exc = nullptr;
    void* ret = g_t.runtime_invoke(g_sdk_sound_method, nullptr, args, &exc);
    if (exc)
    {
        if (!g_logged_sound_exc.exchange(true, std::memory_order_relaxed))
            log_line("[assethooks] NativeTryInterceptWwiseEvent threw: " + cesium_safe::exception_text(g_t, exc));
    }
    else if (ret)
    {
        handled = unbox_bool(ret);
    }
    return handled;
}

bool call_sdk_cri(void* player, void* asset, int32_t set_mode)
{
    if (!g_t_ready || !g_sdk_cri_method || !g_t.runtime_invoke) return false;
    if (tl_cri_depth > 2) return false;
    DepthGuard guard(tl_cri_depth);
    bool handled = false;
    void* args[3] = { player, asset, &set_mode };
    void* exc = nullptr;
    void* ret = g_t.runtime_invoke(g_sdk_cri_method, nullptr, args, &exc);
    if (exc)
    {
        if (!g_logged_cri_exc.exchange(true, std::memory_order_relaxed))
            log_line("[assethooks] NativeTryInterceptCriAsset threw: " + cesium_safe::exception_text(g_t, exc));
    }
    else if (ret)
    {
        handled = unbox_bool(ret);
    }
    return handled;
}

// 拦截命中时返回非零假 playingID，避免调用方判定播放失败；
// 不用 1u（Wwise 真实 playingID 从 1 开始递增，后续 StopPlayingID(1) 可能误停登录/对局 BGM）。
constexpr uint32_t kFakeInterceptedPlayingId = 0x7FFFFFFFu;

uint32_t Hook_PostEvent2(uint32_t event_id, void* game_obj, void* method_info)
{
    if (g_post2_hits.fetch_add(1, std::memory_order_relaxed) == 0)
        log_line("[assethooks] AkSoundEngine.PostEvent(uint, GameObject) first hit: eventId=" + std::to_string(event_id));

    if (call_sdk_sound(event_id, game_obj, 0, nullptr, nullptr))
        return kFakeInterceptedPlayingId;

    if (!g_real_post2) return 0u;
    DepthGuard guard(tl_real_post_depth);
    return g_real_post2(event_id, game_obj, method_info);
}

uint32_t Hook_PostEvent5(uint32_t event_id, void* game_obj, uint32_t flags, void* callback, void* cookie, void* method_info)
{
    if (g_post5_hits.fetch_add(1, std::memory_order_relaxed) == 0)
        log_line("[assethooks] AkSoundEngine.PostEvent(uint, GameObject, 5) first hit: eventId=" + std::to_string(event_id));

    if (call_sdk_sound(event_id, game_obj, flags, callback, cookie))
        return kFakeInterceptedPlayingId;

    if (!g_real_post5) return 0u;
    DepthGuard guard(tl_real_post_depth);
    return g_real_post5(event_id, game_obj, flags, callback, cookie, method_info);
}

uint32_t Hook_PostEventStr2(void* event_name, void* game_obj, void* method_info)
{
    uint32_t event_id = hash_wwise_name(event_name);
    if (g_post_str2_hits.fetch_add(1, std::memory_order_relaxed) == 0)
        log_line("[assethooks] AkSoundEngine.PostEvent(string, GameObject) first hit: hash=" + std::to_string(event_id));

    if (event_id != 0u && call_sdk_sound(event_id, game_obj, 0, nullptr, nullptr))
        return kFakeInterceptedPlayingId;

    if (!g_real_post_str2) return 0u;
    DepthGuard guard(tl_real_post_depth);
    return g_real_post_str2(event_name, game_obj, method_info);
}

uint32_t Hook_PostEventStr5(void* event_name, void* game_obj, uint32_t flags, void* callback, void* cookie, void* method_info)
{
    uint32_t event_id = hash_wwise_name(event_name);
    if (g_post_str5_hits.fetch_add(1, std::memory_order_relaxed) == 0)
        log_line("[assethooks] AkSoundEngine.PostEvent(string, GameObject, 5) first hit: hash=" + std::to_string(event_id));

    if (event_id != 0u && call_sdk_sound(event_id, game_obj, flags, callback, cookie))
        return kFakeInterceptedPlayingId;

    if (!g_real_post_str5) return 0u;
    DepthGuard guard(tl_real_post_depth);
    return g_real_post_str5(event_name, game_obj, flags, callback, cookie, method_info);
}

uintptr_t Hook_SetAsset(void* player, void* asset, int32_t set_mode, void* method_info)
{
    if (g_set_asset_hits.fetch_add(1, std::memory_order_relaxed) == 0)
        log_line("[assethooks] CriManaPlayerExtentionForAsset.SetAsset first hit");

    if (call_sdk_cri(player, asset, set_mode))
        return 1;

    return g_real_set_asset ? g_real_set_asset(player, asset, set_mode, method_info) : 0;
}

void* find_image(const char* image_stem)
{
    void* domain = g_t.domain_get ? g_t.domain_get() : nullptr;
    if (!domain || !g_t.domain_get_assemblies || !g_t.assembly_get_image || !g_t.image_get_name) return nullptr;
    size_t count = 0;
    void** asms = g_t.domain_get_assemblies(domain, &count);
    if (!asms) return nullptr;
    for (size_t i = 0; i < count; i++)
    {
        if (!asms[i]) continue;
        void* img = g_t.assembly_get_image(asms[i]);
        if (!img) continue;
        const char* name = g_t.image_get_name(img);
        if (!name) continue;
        if (_stricmp(name, image_stem) == 0) return img;
        std::string s(name);
        if (s.size() > 4 && _stricmp(s.c_str() + s.size() - 4, ".dll") == 0)
        {
            if (_strnicmp(s.c_str(), image_stem, s.size() - 4) == 0 && strlen(image_stem) == s.size() - 4)
                return img;
        }
    }
    return nullptr;
}

bool install_hook(void* method, void* detour, void** orig_out, const char* label)
{
    if (!method) return false;
    void* target = *reinterpret_cast<void**>(method);
    if (!target)
    {
        log_line(std::string("[assethooks] ") + label + ": methodPointer null");
        return false;
    }
    MH_STATUS st = MH_CreateHook(target, detour, orig_out);
    if (st != MH_OK && st != MH_ERROR_ALREADY_CREATED)
    {
        log_line(std::string("[assethooks] ") + label + ": MH_CreateHook failed (" + std::to_string((int)st) + ")");
        return false;
    }
    st = MH_EnableHook(target);
    if (st != MH_OK && st != MH_ERROR_ENABLED)
    {
        log_line(std::string("[assethooks] ") + label + ": MH_EnableHook failed (" + std::to_string((int)st) + ")");
        return false;
    }
    log_line(std::string("[assethooks] hooked ") + label);
    return true;
}

void* find_post_event(void* ak_class, uint32_t param_count, const char* first_param_type, const char* second_param_type)
{
    if (!ak_class || param_count < 2 || !first_param_type || !second_param_type ||
        !g_t.class_get_methods || !g_t.method_get_name || !g_t.method_get_param_count ||
        !g_t.method_get_param || !g_t.type_get_name)
        return nullptr;
    std::string seen;
    void* iter = nullptr;
    for (;;)
    {
        void* m = g_t.class_get_methods(ak_class, &iter);
        if (!m) break;
        const char* mn = g_t.method_get_name(m);
        if (!mn || strcmp(mn, "PostEvent") != 0) continue;
        if (g_t.method_get_param_count(m) != param_count) continue;
        void* p0 = g_t.method_get_param(m, 0);
        void* p1 = g_t.method_get_param(m, 1);
        const char* p0_name = p0 ? g_t.type_get_name(p0) : nullptr;
        const char* p1_name = p1 ? g_t.type_get_name(p1) : nullptr;
        if (p0_name && p1_name &&
            strcmp(p0_name, first_param_type) == 0 &&
            strcmp(p1_name, second_param_type) == 0)
            return m;
        if (!seen.empty()) seen += "; ";
        seen += "(";
        seen += p0_name ? p0_name : "?";
        seen += ", ";
        seen += p1_name ? p1_name : "?";
        seen += ")";
    }
    log_line("[assethooks] AkSoundEngine.PostEvent(" + std::to_string(param_count) + ": " +
             first_param_type + ", " + second_param_type + ") not found; candidates: " +
             (seen.empty() ? std::string("(none)") : seen));
    return nullptr;
}

} // namespace

namespace cesium::assets
{

bool install(const cesium_safe::il2cpp_tbl& tbl)
{
    g_t = tbl;
    g_t_ready = tbl.domain_get && tbl.domain_get_assemblies && tbl.assembly_get_image &&
                tbl.image_get_name && tbl.class_from_name && tbl.class_get_method_from_name &&
                tbl.runtime_invoke && tbl.object_unbox;

    if (!g_t_ready)
    {
        log_line("[assethooks] required il2cpp exports missing; skipping native asset hooks");
        return false;
    }

    MH_STATUS mh = MH_Initialize();
    if (mh != MH_OK && mh != MH_ERROR_ALREADY_INITIALIZED)
    {
        log_line("[assethooks] MinHook init failed: " + std::to_string((int)mh));
        return false;
    }

    // 1. 解析 SDK 回调入口
    void* sdk_img = find_image("CesiumLoader.SDK");
    if (!sdk_img)
    {
        log_line("[assethooks] CesiumLoader.SDK image not loaded; skipping native asset hooks");
        return false;
    }

    void* gateway_cls = g_t.class_from_name(sdk_img, "CesiumLoader.SDK.Assets", "AssetGateway");
    if (!gateway_cls)
    {
        log_line("[assethooks] AssetGateway class not found in CesiumLoader.SDK");
        return false;
    }

    g_sdk_sound_method = g_t.class_get_method_from_name(gateway_cls, "NativeTryInterceptWwiseEvent", 5);
    g_sdk_cri_method = g_t.class_get_method_from_name(gateway_cls, "NativeTryInterceptCriAsset", 3);

    int hooked = 0;

    // 2. AkSoundEngine.PostEvent 的 UnityEngine.GameObject 重载
    //    注意: AkSoundEngine 元数据中 System.UInt64 重载排在 UnityEngine.GameObject 重载之前,
    //    必须同时匹配第 0 与第 1 个参数类型, 否则会误挂到游戏未调用的 UInt64 重载上。
    if (g_sdk_sound_method)
    {
        void* ak_img = find_image("AK.Wwise.Unity.API");
        void* ak_cls = ak_img ? g_t.class_from_name(ak_img, "", "AkSoundEngine") : nullptr;
        if (ak_cls)
        {
            if (install_hook(find_post_event(ak_cls, 2, "System.UInt32", "UnityEngine.GameObject"),
                             reinterpret_cast<void*>(&Hook_PostEvent2),
                             reinterpret_cast<void**>(&g_real_post2),
                             "AkSoundEngine.PostEvent(uint, GameObject)"))
                hooked++;

            if (install_hook(find_post_event(ak_cls, 5, "System.UInt32", "UnityEngine.GameObject"),
                             reinterpret_cast<void*>(&Hook_PostEvent5),
                             reinterpret_cast<void**>(&g_real_post5),
                             "AkSoundEngine.PostEvent(uint, GameObject, uint, EventCallback, object)"))
                hooked++;

            if (g_t.string_chars)
            {
                if (install_hook(find_post_event(ak_cls, 2, "System.String", "UnityEngine.GameObject"),
                                 reinterpret_cast<void*>(&Hook_PostEventStr2),
                                 reinterpret_cast<void**>(&g_real_post_str2),
                                 "AkSoundEngine.PostEvent(string, GameObject)"))
                    hooked++;

                if (install_hook(find_post_event(ak_cls, 5, "System.String", "UnityEngine.GameObject"),
                                 reinterpret_cast<void*>(&Hook_PostEventStr5),
                                 reinterpret_cast<void**>(&g_real_post_str5),
                                 "AkSoundEngine.PostEvent(string, GameObject, uint, EventCallback, object)"))
                    hooked++;
            }
        }
        else
        {
            log_line("[assethooks] AkSoundEngine class not found (skipping Wwise hooks)");
        }
    }

    // 3. CriManaPlayerExtentionForAsset.SetAsset(Player, CriManaUsmAsset, SetMode)
    if (g_sdk_cri_method)
    {
        void* cri_img = find_image("CriMw.CriWare.Assets.Runtime");
        void* cri_cls = cri_img ? g_t.class_from_name(cri_img, "CriWare.Assets", "CriManaPlayerExtentionForAsset") : nullptr;
        if (cri_cls)
        {
            void* set_asset = g_t.class_get_method_from_name(cri_cls, "SetAsset", 3);
            if (install_hook(set_asset,
                             reinterpret_cast<void*>(&Hook_SetAsset),
                             reinterpret_cast<void**>(&g_real_set_asset),
                             "CriManaPlayerExtentionForAsset.SetAsset"))
                hooked++;
        }
        else
        {
            log_line("[assethooks] CriManaPlayerExtentionForAsset class not found (skipping CRI hook)");
        }
    }

    log_line("[assethooks] installed " + std::to_string(hooked) + " native AOT asset hook(s)");
    return hooked > 0;
}

} // namespace cesium::assets
