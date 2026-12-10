#!/usr/bin/env python3
"""从正式品牌标生成浏览器扩展所需的 PNG 图标。

真相源：ui/public/favicon.svg（与 ui/src/components/brand/BrandLogo.tsx 同一枚「开口环 C + 缺口圆点」）。
桌面版 src/TaxAssistant/resources/icon-yuncai.ico 是旧「财」字标，不用于本扩展。

流程：headless Chromium 按目标尺寸原生光栅化 SVG（浏览器自己在该尺寸下的抗锯齿结果，
      比"512 母版再缩放"更锐利，16px 工具栏图标尤其明显）。
依赖：Chromium（优先用 PLAYWRIGHT_CHROMIUM 环境变量，其次自动找 ms-playwright 缓存）。

用法：
    python scripts/gen_icons.py
输出：
    public/icons/icon16.png / icon32.png / icon48.png / icon128.png
"""

from __future__ import annotations

import os
import shutil
import subprocess
import sys
import tempfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
REPO = ROOT.parent.parent  # 仓库根：src/YunCaiTaxExtension -> src -> <repo>
SVG = REPO / "ui" / "public" / "favicon.svg"
OUT_DIR = ROOT / "public" / "icons"
SIZES = (16, 32, 48, 128)


def find_chrome() -> str | None:
    """定位可用的 Chromium/Chrome 可执行文件。"""
    env = os.environ.get("PLAYWRIGHT_CHROMIUM")
    if env and Path(env).exists():
        return env

    candidates: list[Path] = []
    local_ms = Path.home() / "AppData" / "Local" / "ms-playwright"
    if local_ms.exists():
        candidates += sorted(local_ms.glob("chromium-*/chrome-win*/chrome.exe"))
        candidates += sorted(local_ms.glob("chromium-*/chrome-linux*/chrome"))
        candidates += sorted(local_ms.glob("chromium-*/chrome-mac*/Chromium.app/Contents/MacOS/Chromium"))
    for name in ("chrome.exe", "chrome", "google-chrome", "msedge.exe"):
        found = shutil.which(name)
        if found:
            candidates.append(Path(found))
    for path in candidates:
        if path.exists():
            return str(path)
    return None


def render(chrome: str, workdir: Path, size: int) -> Path:
    """把 SVG 按目标尺寸原生渲染成透明底 PNG。"""
    svg = SVG.read_text(encoding="utf-8")
    page = workdir / f"icon{size}.html"
    page.write_text(
        "<!doctype html><html><head><meta charset='utf-8'><style>"
        "html,body{margin:0;padding:0;background:transparent}"
        f"svg{{display:block;width:{size}px;height:{size}px}}"
        f"</style></head><body>{svg}</body></html>",
        encoding="utf-8",
    )
    out = workdir / f"icon{size}.png"
    subprocess.run(
        [
            chrome,
            "--headless",
            "--disable-gpu",
            "--hide-scrollbars",
            "--force-device-scale-factor=1",
            f"--window-size={size},{size}",
            "--default-background-color=00000000",
            f"--screenshot={out}",
            page.as_uri(),
        ],
        check=True,
        capture_output=True,
    )
    if not out.exists():
        raise RuntimeError(f"Chromium 截图失败：未生成 icon{size}.png")
    return out


def main() -> int:
    if not SVG.exists():
        print(f"找不到品牌标：{SVG}", file=sys.stderr)
        return 1
    chrome = find_chrome()
    if not chrome:
        print("未找到 Chromium/Chrome。请设置 PLAYWRIGHT_CHROMIUM 环境变量指向可执行文件。", file=sys.stderr)
        return 1

    OUT_DIR.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory() as tmp:
        workdir = Path(tmp)
        for size in SIZES:
            rendered = render(chrome, workdir, size)
            target = OUT_DIR / f"icon{size}.png"
            shutil.copyfile(rendered, target)
            print(f"已生成 {target.relative_to(ROOT)}（{size}x{size}）")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
