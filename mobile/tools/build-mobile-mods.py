"""Build mobile overlay, API, and mobile-adapted built-in mods from CesiumLoader."""
import argparse
import json
from pathlib import Path
import re
import shutil
import subprocess


MOBILE_ROOT = Path(__file__).resolve().parent.parent
REPO_ROOT = MOBILE_ROOT.parent
MODS_ROOT = MOBILE_ROOT / 'mods'
LICENSES_DIR = MOBILE_ROOT / 'licenses'


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument('--refs', type=Path, default=REPO_ROOT / 'refs/game', help='Game reference DLL directory')
    parser.add_argument('--sdk', type=Path, default=REPO_ROOT / 'loader/CesiumLoader.SDK/bin/Release/netstandard2.0/CesiumLoader.SDK.dll', help='CesiumLoader.SDK.dll path')
    parser.add_argument('--out', type=Path, default=REPO_ROOT / 'build/mobile-overlay/assets', help='Output staged assets directory')
    args = parser.parse_args()

    refs = args.refs.resolve()
    sdk = args.sdk.resolve()
    staged = args.out.resolve()
    if not sdk.is_file():
        raise SystemExit(f'Missing SDK DLL: {sdk}')
    if not refs.is_dir():
        raise SystemExit(f'Missing game refs dir: {refs}')

    def build_proj(proj_dir: Path) -> None:
        subprocess.run(
            [
                'dotnet', 'build', str(proj_dir),
                '-c', 'Release', '--nologo',
                f'-p:GameRefs={refs}',
                f'-p:CesiumSdkDll={sdk}',
            ],
            check=True,
        )

    build_proj(MODS_ROOT / 'SpeedHackMod')
    build_proj(MODS_ROOT / 'FreeCameraMod')
    build_proj(MODS_ROOT / 'LanguageUnlockMod')
    build_proj(MODS_ROOT / 'AndroidFontMod')

    overlay_bin = MODS_ROOT / 'CesiumOverlayMod/bin/Release/netstandard2.0'
    api = overlay_bin / 'CesiumLoader.Mobile.API.dll'
    overlay = overlay_bin / 'CesiumOverlayMod.dll'
    speed = MODS_ROOT / 'SpeedHackMod/bin/Release/netstandard2.0/SpeedHackMod.dll'
    camera = MODS_ROOT / 'FreeCameraMod/bin/Release/netstandard2.0/FreeCameraMod.dll'
    language = MODS_ROOT / 'LanguageUnlockMod/bin/Release/netstandard2.0/LanguageUnlockMod.dll'

    overlay_bytes = overlay.read_bytes()
    for stripped_type in ('InvalidDataException', 'StringInfo'):
        if stripped_type.encode() + b'\0' in overlay_bytes:
            raise SystemExit(f'CesiumOverlayMod references {stripped_type}, unavailable on Android')

    if staged.exists():
        shutil.rmtree(staged)
    staged.mkdir(parents=True, exist_ok=True)
    shutil.copy2(api, staged / 'CesiumLoader.Mobile.API.dll')

    overlay_target = staged / 'mods/CesiumOverlayMod'
    overlay_target.mkdir(parents=True, exist_ok=True)
    shutil.copy2(overlay, overlay_target / 'CesiumOverlayMod.dll')
    shutil.copy2(MODS_ROOT / 'CesiumOverlayMod/overlay.png', overlay_target / 'overlay.png')
    entry = (MODS_ROOT / 'CesiumOverlayMod/ModEntry.cs').read_text(encoding='utf-8')
    overlay_version = re.search(r'const string OverlayVersion = "([0-9.]+)"', entry).group(1)

    icons_target = overlay_target / 'icons'
    icons_target.mkdir(parents=True, exist_ok=True)
    for icon in (MODS_ROOT / 'CesiumOverlayMod/icons').glob('*.png'):
        shutil.copy2(icon, icons_target / icon.name)

    (overlay_target / 'CesiumOverlayMod.json').write_text(json.dumps({
        'id': 'CesiumOverlayMod',
        'name': 'Cesium Android FloatingWindow',
        'version': overlay_version,
        'author': 'TenkinMori/囚鱼玖',
        'description': '为CesiumLoader安卓端定制的悬浮窗口',
        'sdkVersion': '2.8.6',
        'permissions': 141,
        'platforms': ['android'],
        'dependencies': [],
    }, ensure_ascii=False), encoding='utf-8')

    licenses_target = overlay_target / 'licenses'
    licenses_target.mkdir(exist_ok=True)
    for lic in LICENSES_DIR.glob('*'):
        shutil.copy2(lic, licenses_target / lic.name)
    shutil.copy2(REPO_ROOT / 'LICENSE', licenses_target / 'Cesium-Android-Direct-AGPL-3.0.txt')

    speed_target = staged / 'mods/SpeedHackMod'
    speed_target.mkdir(parents=True, exist_ok=True)
    shutil.copy2(speed, speed_target / 'SpeedHackMod.dll')
    (speed_target / 'SpeedHackMod.json').write_text(json.dumps({
        'id': 'SpeedHackMod',
        'name': '变速（仅悬浮窗控制）',
        'version': '2.5.5-android-panel',
        'author': 'Cesium Android',
        'description': '每次启动保持 1 倍，忽略历史倍率和键盘热键，仅通过游戏内悬浮窗控制。',
        'sdkVersion': '2.8.6',
        'permissions': 132,
        'dependencies': [],
    }, ensure_ascii=False), encoding='utf-8')
    shutil.copytree(licenses_target, speed_target / 'licenses', dirs_exist_ok=True)

    camera_target = staged / 'mods/FreeCameraMod'
    camera_target.mkdir(parents=True, exist_ok=True)
    shutil.copy2(camera, camera_target / 'FreeCameraMod.dll')
    (camera_target / 'FreeCameraMod.json').write_text(json.dumps({
        'id': 'FreeCameraMod',
        'name': '自由相机（双指缩放）',
        'version': '2.7.2-android-pinch',
        'author': 'Cesium Android',
        'description': '仅双指距离变化缩放；双指平移和扭转不旋转镜头。',
        'sdkVersion': '2.8.6',
        'permissions': 97,
        'dependencies': [],
    }, ensure_ascii=False), encoding='utf-8')
    shutil.copytree(licenses_target, camera_target / 'licenses', dirs_exist_ok=True)

    language_target = staged / 'mods/LanguageUnlockMod'
    language_target.mkdir(parents=True, exist_ok=True)
    shutil.copy2(language, language_target / 'LanguageUnlockMod.dll')
    shutil.copy2(MODS_ROOT / 'LanguageUnlockMod/LanguageUnlockMod.json', language_target / 'LanguageUnlockMod.json')
    shutil.copy2(MODS_ROOT / 'LanguageUnlockMod/README.md', language_target / 'README.md')
    shutil.copytree(MODS_ROOT / 'LanguageUnlockMod/data', language_target / 'data', dirs_exist_ok=True)

    print(f'Staged mobile overlay, API, and adapted mods into {staged}')


if __name__ == '__main__':
    main()
