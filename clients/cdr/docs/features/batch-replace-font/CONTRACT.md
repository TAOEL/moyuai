# 批量替换字体契约

## 复用 Action

| Action | 用途 |
| --- | --- |
| `fontManagerReadDocumentFonts` | 读取当前文档已使用字体 |
| `fontManagerApplyFont` | 按来源字体批量替换为目标字体 |

## 新增 Action

### `batchReplaceFontCreateDocumentList`

用途：在当前 CorelDRAW 文档画布生成已用字体清单文本对象。

请求 payload：

```json
{
  "fonts": [
    {
      "family": "Arial",
      "count": 2,
      "pageNumbers": [1, 3]
    }
  ]
}
```

成功响应 payload：

```json
{
  "action": "batchReplaceFontCreateDocumentList",
  "createdShapeCount": 1,
  "totalFamilies": 1
}
```

错误：

- `NoDocument`：当前没有打开文档。
- `InvalidPayload`：未传入有效字体列表。
- `ComException`：CorelDRAW 创建文本对象失败。

## COM 边界

- UI 只传递字体名、出现次数和页码等普通数据。
- UI 不持有 `Document`、`Layer`、`Shape` 等 COM 对象。
- 画布生成清单由 adapter 在短生命周期 COM 调度中完成。
