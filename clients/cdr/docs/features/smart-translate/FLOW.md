# 智能翻译流程

## 入口

```text
启动台 / 功能市场
  -> NativeToolWindowManager.SmartTranslate
  -> SmartTranslatePanel
```

## 选中获取

```text
SmartTranslatePanel
  -> Actions.SmartTranslateReadSelectionText
  -> SmartTranslateService.ReadSelectionTextAsync
  -> SelectionSnapshotService.CaptureAsync
  -> ICorelDocumentAdapter.GetSelectionTextAsync
  -> IComDispatcher
```

## 翻译

```text
SmartTranslatePanel
  -> Actions.SmartTranslateRun
  -> SmartTranslateService.RunAsync
  -> ITranslationClient.TranslateAsync
  -> OpenAI-compatible chat completions endpoint
  -> 输出卡片
```

## 应用回画布

```text
输出卡片按钮
  -> Actions.SmartTranslateApplyText / SmartTranslateInsertText
  -> SmartTranslateService
  -> ICorelDocumentAdapter.ReplaceSelectionTextAsync / InsertTranslatedTextAsync
  -> IComDispatcher
  -> CorelDRAW COM
```

## 截图获取

```text
SmartTranslatePanel
  -> Actions.SmartTranslateCaptureSelectionImage
  -> SmartTranslateService.CaptureSelectionImageAsync
  -> ICorelDocumentAdapter.CaptureSelectionImageAsync
  -> V1 返回 OCR 未配置状态
```
