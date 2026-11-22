"""CDR 冒烟：在 pip 虚拟桌面上「启动宿主 → 清启动弹窗 → 开面板 → 重跑自测 → 判定」。
由 computer_use_tool 以 cu 平面执行，一条命令跑完，不再逐张截图识别坐标。

用法：
    import runpy, sys
    sys.argv = ["ds_panel_smoke.py", "25"]
    runpy.run_path(r"C:\\...\\scripts/smoke/ds_panel_smoke.py", run_name="__main__")
    可选参数：--skip-launch（宿主已在运行）、--no-restart（只开一次面板）

为什么坐标写死：面板与弹窗位置由宿主固定渲染，抓一次确认后复用，比每次截图识别快且省 token。
"""

import json
import os
import sys
import time

import seed_computer_use as cu

VERSIONS = {
    "25": {
        "exe": r"C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\CorelDRW.exe",
        "addon": r"C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\DesignStudioPoc",
    },
    "26": {
        "exe": r"C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64\CorelDRW.exe",
        "addon": r"C:\Program Files\Corel\CorelDRAW Graphics Suite\26\Programs64\Addons\DesignStudioPoc",
    },
    "27": {
        "exe": r"C:\Program Files\Corel\CorelDRAW Graphics Suite\27\Programs64\CorelDRW.exe",
        "addon": r"C:\Program Files\Corel\CorelDRAW Graphics Suite\27\Programs64\Addons\DesignStudioPoc",
    },
}

# pip 桌面 1920x1080 下的固定点击点（cu 相对坐标 0-1000）。
MENU = {
    "docker_entry": (355, 280),     # 菜单里的「泊坞窗(D)」
    "ds_panel_item": (448, 945),    # 子菜单底部「DESIGN STUDIO 0.1.0」
}
DIALOG = {
    "bitmap_ignore": (640, 572),    # 「读取…位图时出错」的「忽略(I)」
    "read_error_ok": (635, 541),    # 「错误的 正在读取…文件」的「OK」
}

STARTUP_WAIT = 16
PANEL_WAIT = 4
RESULT_TIMEOUT = 150


def launch_host(exe):
    """用 Win+R 输入完整命令行启动，纯键盘，不需要点按钮定位。"""
    cu.hotkey("win", "r")
    time.sleep(1.2)
    cu.type('"' + exe + '"')
    time.sleep(0.6)
    cu.press("enter")


def dismiss_dialogs():
    """启动弹窗已从根上消掉（CDR 的自动备份目录改到了空的独立目录），
    所以这里只按 Esc 兜底清掉偶发提示框，**不再盲点坐标**——盲点过两次，
    有一次误点了欢迎屏的「新文档」卡片，把用户文件翻开来了。"""
    cu.screenshot()
    cu.press("esc")
    time.sleep(0.8)
    cu.press("esc")


def open_panel():
    cu.hotkey("alt", "w")
    time.sleep(1.2)
    # cu 的指针接口要求先有一次截图；只为满足约束，不做识别。
    cu.screenshot()
    cu.click(*MENU["docker_entry"])
    time.sleep(1.2)
    cu.screenshot()
    cu.click(*MENU["ds_panel_item"])
    time.sleep(PANEL_WAIT)


def wait_result(result_file, timeout):
    """轮询结果文件；自测把 total/failed 写进去，脚本据此判定，不再读界面文字。"""
    deadline = time.time() + timeout
    while time.time() < deadline:
        if os.path.exists(result_file):
            time.sleep(0.5)
            try:
                with open(result_file, "r", encoding="utf-8") as handle:
                    return json.load(handle)
            except Exception:
                pass
        time.sleep(2)
    return None


def main():
    version = sys.argv[1] if len(sys.argv) > 1 else "25"
    info = VERSIONS[version]
    result_file = os.path.join(info["addon"], "selftest-result.json")

    # 先删旧结果，避免把上一轮的 PASS/FAIL 当成这一轮的。
    if os.path.exists(result_file):
        os.remove(result_file)

    cu.switch_desktop("pip")
    time.sleep(1)
    if "--skip-launch" in sys.argv:
        print("[1/5] 跳过启动（宿主已在运行）")
    else:
        print("[1/5] 启动宿主:", info["exe"])
        launch_host(info["exe"])
        time.sleep(STARTUP_WAIT)

    print("[2/5] 清启动弹窗")
    dismiss_dialogs()

    print("[3/5] 打开面板")
    open_panel()

    if "--restart-panel" in sys.argv:
        # 仅当上一轮自测确实被弹窗挡死时才用：关掉面板再开一次。
        print("[4/5] 重跑自测（关闭并重新打开面板）")
        open_panel()
        time.sleep(2)
        open_panel()

    # 关键：面板一打开自测就开始跑，期间绝不能发任何键盘/鼠标（Esc 会清选区，
    # 直接把 S6 的 selectionChanged 打断），这里只静默等结果文件。
    print("[4/5] 等自测跑完（期间不做任何输入）")
    summary = wait_result(result_file, RESULT_TIMEOUT)

    if not summary:
        print("TIMEOUT 未拿到结果文件:", result_file)
        print("       排查顺序：面板是否真打开 → 授权是否有效 → 看 cdr2024-poc.log 最后 20 行")
        sys.exit(1)

    total = summary.get("total", 0)
    failed = int(summary.get("failed", 0))
    names = summary.get("failedNames", [])
    print("total=%s failed=%s hostBuild=%s" % (total, failed, summary.get("hostBuild", "")))
    if names:
        print("失败用例:", "、".join(names))
    print(("PASS  %s/%s" if failed == 0 else "FAIL  %s/%s") % (total - failed, total))
    sys.exit(0 if failed == 0 else 2)


if __name__ == "__main__":
    main()
