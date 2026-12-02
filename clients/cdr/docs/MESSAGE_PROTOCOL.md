# 通信协议

Web 与 Native 之间只通过 JSON DTO 通信。Web 层不得传递或保存 COM 对象。

## RequestDto

```json
{
  "version": "1.0",
  "requestId": "uuid",
  "action": "convertText",
  "payload": {}
}
```

字段说明：

- `version`：协议版本，当前固定为 `1.0`。
- `requestId`：请求唯一 ID，用于匹配响应。
- `action`：命令名，对应 `src/Shared/Actions.cs`。
- `payload`：JSON 参数对象。

Native 端会把缺失的 `payload` 归一化为空对象。非法 JSON、空请求体或无法反序列化的请求必须返回 `INVALID_PAYLOAD`，不得让异常冒泡到 CorelDRAW 宿主。

## ResponseDto

```json
{
  "version": "1.0",
  "requestId": "uuid",
  "success": true,
  "errorCode": null,
  "message": "",
  "payload": {}
}
```

失败响应必须提供 `errorCode` 和可读 `message`。

## EventDto

```json
{
  "event": "task.progress",
  "timestamp": 1716600000,
  "payload": {}
}
```

事件用于任务进度、状态变更、恢复流程和宿主事件同步。

## 标准错误码

- `NO_DOCUMENT`：当前没有打开文档。
- `EMPTY_SELECTION`：当前没有有效选区。
- `INVALID_PAYLOAD`：参数非法。
- `WEBVIEW_NOT_READY`：WebView2 或原生桥接不可用。
- `COM_EXCEPTION`：COM 调用异常。
- `TASK_CANCELLED`：任务被取消或超时。
- `STATE_FORBIDDEN`：当前插件状态不允许执行业务命令。
- `CLOUD_NOT_CONFIGURED`：云授权客户端未初始化。
- `COMMAND_NOT_ALLOWED`：命令未在授权策略中登记，默认拒绝。
- `ONLINE_REQUIRED`：未登录、未激活，或设备/授权凭证失效。
- `ENTITLEMENT_REQUIRED`：当前授权不含该工具所需权益。
- `CLOUD_UNAVAILABLE`：联网授权校验失败，离线不可用。

## 容错规则

- WebView2 收到的消息先经过 `BridgeJsonSerializer.TryDeserializeRequest`。
- JSON 解析失败时，Native 返回标准失败响应，不进入 `BridgeDispatcher`，也不创建业务任务 token。
- `PluginLifecycleManager` 的 Web 消息入口必须捕获所有异常；兜底响应发送失败也只写日志。
- 任何坏消息都不能触发第二个 WebView2、不能改变当前文档、不能绕过状态机。

## 当前 Action

- `echo`
- `getState`
- `detectToolRuntime`
- `detectConvertText`
- `convertText`
- `centerObjects`
- `cleanupRedundant`
- `normalizeSize`
- `batchExport`
- `batchLayoutBindSelection`
- `batchLayoutCaptureTemplate`
- `batchLayout`
- `cancelCurrentTask`
- `cloud.login`
- `cloud.activate`
- `cloud.status`
- `cloud.logout`
- `cloud.ensure`

工具级 action 的 payload、response 和事件契约见 `docs/BRIDGE_API_CONTRACT.md`。本文件只描述底层消息 DTO 和容错规则。
