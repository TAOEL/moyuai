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
    "autobackup_cancel": (545, 536),  # 「发现多个自动备份文件」的「取消」；没弹窗时落在画布空白，只清选区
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
    """不再做任何点击。自动备份询问框的根源已解决（把 %TEMP% 里遗留的「备份*.CDR」移出即可），
    而盲点会落到欢迎屏的最近文件卡片上、把用户文件翻开——已发生两次，必须停。
    若偶发弹框，自测会因 ActiveDocument 为 null 失败，脚本保留现场供人工判断。"""
    return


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
    print("[2/5] 清启动弹窗")
    # 自动备份询问框的根源已解决（把 %TEMP% 里遗留的「备份*.CDR」移出即可），
    # 因此这里**不再做任何盲点**：盲点会落到欢迎屏的最近文件卡片上，把用户文件翻开。
    # 若偶尔仍弹框，事件里会因 ActiveDocument 为 null 失败，脚本保留现场供人工判断。
    dismiss_dialogs()

    print("[3/5] 等自测跑完（面板会随工作区自动出现，先不碰任何输入）")
    summary = wait_result(result_file, 120)

    if not summary:
        # 只有面板确实没自动出现时才点菜单；这一步会带来误点风险，所以放在兜底位置。
        print("      面板未自动出现，改用手动打开一次")
        open_panel()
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
