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

// 重入保护: 托管侧转发/回放时避免递归进入原生 hook
thread_local int tl_audio_depth = 0;
thread_local int tl_cri_depth = 0;

// ---------- 1. AkSoundEngine.PostEvent(uint, GameObject) ----------

using Fn_PostEvent2 = uint32_t (*)(uint32_t event_id, void* game_obj, void* method_info);
Fn_PostEvent2 g_real_post2 = nullptr;
std::atomic<long> g_post2_hits{ 0 };

// ---------- 2. AkSoundEngine.PostEvent(uint, GameObject, uint, EventCallback, object) ----------

using Fn_PostEvent5 = uint32_t (*)(uint32_t event_id, void* game_obj, uint32_t flags, void* callback, void* cookie, void* method_info);
Fn_PostEvent5 g_real_post5 = nullptr;
std::atomic<long> g_post5_hits{ 0 };

// ---------- 3. CriManaPlayerExtentionForAsset.SetAsset(Player, CriManaUsmAsset, SetMode) ----------

using Fn_SetAsset = uintptr_t (*)(void* player, void* asset, int32_t set_mode, void* method_info);
Fn_SetAsset g_real_set_asset = nullptr;
std::atomic<long> g_set_asset_hits{ 0 };

bool unbox_bool(void* boxed)
{
    if (!boxed || !g_t.object_unbox) return false;
    void* p = g_t.object_unbox(boxed);
    return p && (*reinterpret_cast<uint8_t*>(p) != 0);
}

bool call_sdk_sound(uint32_t event_id, void* game_obj, uint32_t flags, void* callback, void* cookie)
{
    if (!g_t_ready || !g_sdk_sound_method || !g_t.runtime_invoke) return false;
    if (tl_audio_depth > 2) return false;
    tl_audio_depth++;
    bool handled = false;
    void* args[5] = { &event_id, game_obj, &flags, callback, cookie };
    void* exc = nullptr;
    void* ret = g_t.runtime_invoke(g_sdk_sound_method, nullptr, args, &exc);
    if (!exc && ret)
        handled = unbox_bool(ret);
    tl_audio_depth--;
    return handled;
}

bool call_sdk_cri(void* player, void* asset, int32_t set_mode)
{
    if (!g_t_ready || !g_sdk_cri_method || !g_t.runtime_invoke) return false;
    if (tl_cri_depth > 2) return false;
    tl_cri_depth++;
    bool handled = false;
    void* args[3] = { player, asset, &set_mode };
    void* exc = nullptr;
    void* ret = g_t.runtime_invoke(g_sdk_cri_method, nullptr, args, &exc);
    if (!exc && ret)
        handled = unbox_bool(ret);
    tl_cri_depth--;
    return handled;
}

uint32_t Hook_PostEvent2(uint32_t event_id, void* game_obj, void* method_info)
{
    if (g_post2_hits.fetch_add(1, std::memory_order_relaxed) == 0)
        log_line("[assethooks] AkSoundEngine.PostEvent(2) first hit: eventId=" + std::to_string(event_id));

    if (call_sdk_sound(event_id, game_obj, 0, nullptr, nullptr))
        return 1u;

    return g_real_post2 ? g_real_post2(event_id, game_obj, method_info) : 0u;
}

uint32_t Hook_PostEvent5(uint32_t event_id, void* game_obj, uint32_t flags, void* callback, void* cookie, void* method_info)
{
    if (g_post5_hits.fetch_add(1, std::memory_order_relaxed) == 0)
        log_line("[assethooks] AkSoundEngine.PostEvent(5) first hit: eventId=" + std::to_string(event_id));

    if (call_sdk_sound(event_id, game_obj, flags, callback, cookie))
        return 1u;

    return g_real_post5 ? g_real_post5(event_id, game_obj, flags, callback, cookie, method_info) : 0u;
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

void* find_post_event(void* ak_class, uint32_t param_count, const char* first_param_type)
{
    if (!ak_class || !g_t.class_get_methods || !g_t.method_get_name || !g_t.method_get_param_count || !g_t.method_get_param || !g_t.type_get_name)
        return nullptr;
    void* iter = nullptr;
    for (;;)
    {
        void* m = g_t.class_get_methods(ak_class, &iter);
        if (!m) break;
        const char* mn = g_t.method_get_name(m);
        if (!mn || strcmp(mn, "PostEvent") != 0) continue;
        if (g_t.method_get_param_count(m) != param_count) continue;
        void* p0 = g_t.method_get_param(m, 0);
        const char* p0_name = p0 ? g_t.type_get_name(p0) : nullptr;
        if (p0_name && strcmp(p0_name, first_param_type) == 0)
            return m;
    }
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

    // 2. AkSoundEngine.PostEvent (uint, GameObject) & (uint, GameObject, uint, EventCallback, object)
    if (g_sdk_sound_method)
    {
        void* ak_img = find_image("AK.Wwise.Unity.API");
        void* ak_cls = ak_img ? g_t.class_from_name(ak_img, "", "AkSoundEngine") : nullptr;
        if (ak_cls)
        {
            if (install_hook(find_post_event(ak_cls, 2, "System.UInt32"),
                             reinterpret_cast<void*>(&Hook_PostEvent2),
                             reinterpret_cast<void**>(&g_real_post2),
                             "AkSoundEngine.PostEvent(uint, GameObject)"))
                hooked++;

            if (install_hook(find_post_event(ak_cls, 5, "System.UInt32"),
                             reinterpret_cast<void*>(&Hook_PostEvent5),
                             reinterpret_cast<void**>(&g_real_post5),
                             "AkSoundEngine.PostEvent(uint, GameObject, uint, EventCallback, object)"))
                hooked++;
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
