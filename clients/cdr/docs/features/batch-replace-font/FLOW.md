# 批量替换字体流程

## 打开入口

```text
启动台 / 功能市场
  -> NativeToolWindowManager.BatchReplaceFont
  -> BatchReplaceFontPanel
```

## 读取字体

```text
BatchReplaceFontPanel
  -> Actions.FontManagerReadDocumentFonts
  -> FontManagerService.ReadDocumentFontsAsync
  -> ICorelDocumentAdapter.GetDocumentFontsAsync
```

## 批量替换

```text
BatchReplaceFontPanel
  -> 对每个勾选来源字体发送 Actions.FontManagerApplyFont
  -> FontManagerService.ApplyFontAsync(range=Document)
  -> ICorelDocumentAdapter.ApplyFontAsync
```

## 保存清单

```text
BatchReplaceFontPanel
  -> 用户选择保存目录
  -> 写入 UTF-8 txt 字体清单
```

## 画布生成清单

```text
BatchReplaceFontPanel
  -> Actions.BatchReplaceFontCreateDocumentList
  -> FontManagerService.CreateDocumentFontListAsync
  -> ICorelDocumentAdapter.CreateDocumentFontListAsync
  -> 当前活动页 ActiveLayer.CreateArtisticText
```
