# 2026-07-15 Brand main panel hero asset crash

## Symptom

CDRv25 中通过 Dock 工具条品牌图标打开快捷浮层，再点击 `打开主面板` 后，CorelDRAW 卡死并闪退。

## Evidence

`C:\Users\Administrator\AppData\Local\QiTuCDR\Logs\20260715.log` 中最后一次复现只记录到：

- `Addon split floating dock brand menu opened.`

没有出现正常路径中的：

- `Addon split floating brand center opened: UserCenter`

说明崩溃发生在 `OpenBrandPanel` 创建 / 刷新 WPF 主面板期间。

## Root Cause

热门区 Banner 改为本地图片后，`CreateBrandHeroImageBrush` 使用了 `AppDomain.CurrentDomain.BaseDirectory` 拼接 `Assets\BrandHero\hero-*.png`。

在 CorelDRAW 宿主内该基目录可能是：

```text
C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64
```

但图片实际部署在：

```text
C:\Program Files\Corel\CorelDRAW Graphics Suite\25\Programs64\Addons\QiTuCDR\Assets\BrandHero
```

因此点击 `打开主面板` 默认进入插件应用中心并同步创建热门区时，图片路径解析到错误目录，WPF 图片加载异常发生在 UI 线程，导致宿主不稳定。

## Fix

- `CreateBrandHeroImageBrush` 改为优先通过 `typeof(AddonDockPanelHost).Assembly.Location` 解析 `QiTuCDR.Host.dll` 所在插件目录。
- 保留 `AppDomain.CurrentDomain.BaseDirectory` 作为兼容 fallback。
- 图片不存在或解码失败时记录日志并返回透明背景，禁止未捕获异常打断主面板创建。
- 新增 `BrandHeroAssetsResolveFromAddonAssemblyDirectoryBeforeCorelBaseDirectory` 契约测试，锁定插件目录优先级。

## Verification

- `dotnet build QiTuCDR.sln --no-restore`: pass, 0 warnings.
- `dotnet test QiTuCDR.sln --no-build`: pass, 218/218.
- `dotnet build QiTuCDR.sln -c Release --no-restore`: pass, 0 warnings.
- `dotnet test QiTuCDR.sln -c Release --no-build`: pass, 218/218.

## Status

DONE_WITH_CONCERNS: 自动化已覆盖根因和回归边界；仍需要 CDRv25 真实宿主中复测 `品牌图标 -> 快捷浮层 -> 打开主面板`。
