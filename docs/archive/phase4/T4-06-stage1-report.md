# T4-06 阶段 1 报告：Manifest/keyring canonicalizer 与跨语言验签基础

- 日期：2026-11-27
- 依据：`docs/archive/phase4/T4-06-architecture-review.md`
- 范围：Manifest v1、keyring v1 canonicalizer、Node/C# RSA-PSS-SHA256 验签基础、共享固定向量；不接入服务端发布流程，不启用生产签名。

## 1. 实施内容

- Node 新增 `server/src/catalog/module-manifest.ts`：严格字段校验、unknown/重复 JSON key 检查、UTF-8 无 BOM/LF 规则、canonical bytes、PSS 验签及仅测试用签名函数。
- Node 新增 `server/src/catalog/module-keyring.ts`：keyring 解析、按 keyId 排序的 canonical 行格式、key 状态/有效期/指纹校验、根签名验签。
- C# 新增 `clients/cdr/src/Cloud/Modules/ModuleTrust.cs`：Manifest/keyring 模型、canonicalizer、严格解析、RSA-PSS 验签、SPKI DER/PEM 公钥解析和 base64url 无 padding 处理。
- 共享固定向量 `tests/fixtures/module-signature-v1.json`：只包含公钥和签名，不包含测试私钥；Manifest canonical 368 bytes，keyring canonical 812 bytes。
- Node 测试 `server/test/unit/module-signature.spec.ts`；C# 测试 `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleTrustTests.cs`，测试项目把共享 fixture 复制到 `TestData`。

## 2. 验证结果

```powershell
npm --prefix server test -- --runInBand test/unit/module-signature.spec.ts
dotnet test clients\cdr\tests\Unit\Moyu.Cdr.Tests\Moyu.Cdr.Tests.csproj --filter ModuleTrustTests -v:minimal
```

- Node：5/5 通过，包含固定 canonical hex、Node/`.NET` 双签名、重复 JSON key 拒绝、keyring canonical/root signature、篡改签名拒绝。
- C#：3/3 通过，包含 Manifest canonical 逐字节比对、Node/`.NET` 双签名验证、keyring canonical/root signature 验证。

## 3. 未通过项与剩余风险

- C# 解析器目前没有重复 JSON key 检测；服务端接入时仍要先走 Node 严格 parser 或补齐 C# 检测。
- Node keyring 对未吊销 `revokedAt` 只接受 `null`，C# 接受 `null` 或 `-`，两端语义仍需统一。
- 两端对非 ASCII 控制字符的拒绝规则未完全对齐。
- `ModuleManifestCodec.Canonicalize` 依赖调用方传入强类型对象；调用方必须先使用严格 parser，不能直接把任意 JSON 当作 canonical 输入。

## 4. 变更文件

- `server/src/catalog/module-manifest.ts`
- `server/src/catalog/module-keyring.ts`
- `server/test/unit/module-signature.spec.ts`
- `clients/cdr/src/Cloud/Modules/ModuleTrust.cs`
- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/ModuleTrustTests.cs`
- `clients/cdr/tests/Unit/Moyu.Cdr.Tests/Moyu.Cdr.Tests.csproj`

## 5. 进入条件

- 阶段 2 可以开始：服务端发布验签、制品读取与数据库审计字段。
- 生产密钥仍禁用；D-04/D-05 未确认。
