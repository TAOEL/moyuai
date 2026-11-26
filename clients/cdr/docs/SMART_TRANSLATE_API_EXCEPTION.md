# 智能翻译外网 API 例外说明

`智能翻译` V1 允许使用外网模型 API。这是当前项目红线的受控例外，仅适用于 `smartTranslate*` 功能链路。

## 允许范围

- 允许 `SmartTranslateService` 通过 `ITranslationClient` 调用配置的模型接口。
- 允许本地保存供应商、接口地址、模型名称和 API KEY。
- API KEY 必须使用 Windows 当前用户 DPAPI 保护后保存。

## 禁止范围

- WPF UI 不得直接发起网络请求。
- Web 层不得发起翻译请求或持有 API KEY。
- COM 调度线程不得等待网络请求。
- 不引入账号、支付、云同步积分系统。

## 契约入口

功能级契约见：

```text
docs/features/smart-translate/CONTRACT.md
```

新增 actions：

- `smartTranslateReadSelectionText`
- `smartTranslateCaptureSelectionImage`
- `smartTranslateRun`
- `smartTranslateApplyText`
- `smartTranslateInsertText`
