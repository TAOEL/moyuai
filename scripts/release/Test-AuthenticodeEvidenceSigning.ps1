param(
    [string]$WorkRoot
)

$ErrorActionPreference = "Stop"

# 这个测试脚本只使用“无窗口”的真实运行路径：
# 1) 用 Windows 自带的有效签名文件做正向验证，不向证书存储添加任何测试根；
# 2) 用未签名、篡改、白名单不匹配、参数注入等真实输入做负向验证。
# 受控测试证书需要交互式确认“安全警告”，不能在主桌面无人值守执行；
# 该场景另行在隔离测试环境执行，不能在这里用模拟 status=valid 代替。
$repoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\.."))
$serverRoot = Join-Path $repoRoot "services\cloud"
$npx = (Get-Command npx.cmd).Source
$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$systemSignedPath = "C:\Windows\System32\notepad.exe"
if (-not (Test-Path -LiteralPath $csc)) { throw "csc is missing: $csc" }
if (-not (Test-Path -LiteralPath $systemSignedPath)) { throw "system signed file is missing: $systemSignedPath" }

if ([string]::IsNullOrWhiteSpace($WorkRoot)) {
    $WorkRoot = Join-Path $env:LOCALAPPDATA ("t4-07-authenticode-nogui-" + (Get-Date -Format "yyyyMMddHHmmss"))
}
$WorkRoot = [System.IO.Path]::GetFullPath($WorkRoot)
# 只允许对本次新建的工作目录设置 ACL；传入已存在目录时直接停止，
# 避免误改用户已有目录的权限。
if (Test-Path -LiteralPath $WorkRoot) {
    throw "WorkRoot must be a new directory created by this test run: $WorkRoot"
}
New-Item -ItemType Directory -Path $WorkRoot | Out-Null
# 私钥父目录不能放在共享 Temp 根目录；先把测试工作根和专用父目录
# 收紧成当前执行身份独占，再让 release-keygen 在其中创建 keys 子目录。
Push-Location $serverRoot
try {
    & $npx "ts-node" "--project" "tsconfig.json" "--transpile-only" "scripts/windows-key-acl.ts" "--path" $WorkRoot | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "work root ACL hardening failed" }
    $keyParent = Join-Path $WorkRoot "key-parent"
    New-Item -ItemType Directory -Force -Path $keyParent | Out-Null
    & $npx "ts-node" "--project" "tsconfig.json" "--transpile-only" "scripts/windows-key-acl.ts" "--path" $keyParent | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "key parent ACL hardening failed" }
}
finally {
    Pop-Location
}
$keyDir = Join-Path $keyParent "keys"
$unsignedPath = Join-Path $WorkRoot "unsigned-probe.exe"
$validPath = Join-Path $WorkRoot "signed-valid.exe"
$corruptPath = Join-Path $WorkRoot "corrupt.exe"
$evidencePath = Join-Path $WorkRoot "release-authenticode.json"
$bindingEvidencePath = Join-Path $WorkRoot "release-authenticode-binding.json"
$logPath = Join-Path $WorkRoot "test-output.log"

$results = [ordered]@{}
$systemSignature = Get-AuthenticodeSignature -LiteralPath $systemSignedPath
if ($systemSignature.Status -ne "Valid") { throw "system signed file is not Valid: $($systemSignature.Status)" }
if ($null -eq $systemSignature.SignerCertificate) { throw "system signed file has no signer" }
$systemThumbprint = [string]$systemSignature.SignerCertificate.Thumbprint

function Assert-True([bool]$Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
}

function Invoke-Process([string]$FilePath, [string[]]$Arguments) {
    $output = & $FilePath @Arguments 2>&1 | Out-String
    return [pscustomobject]@{ ExitCode = $LASTEXITCODE; Output = $output }
}

function Invoke-EvidenceSigner(
    [string]$PackagePath,
    [string]$OutputPath,
    [string]$Thumbprints,
    [string]$Mode = "test",
    [string]$NodeEnv = "test",
    [string[]]$ExtraArguments = @(),
    [string]$KeyId = "release-test-2026-13",
    [string]$PrivateKeyName = "authenticode-private.pem",
    [string]$PublicKeyName = "authenticode-public.pem"
) {
    $previousMode = $env:RELEASE_TRUST_MODE
    $previousTest = $env:RELEASE_AUTHENTICODE_TEST_THUMBPRINTS
    $previousProd = $env:RELEASE_AUTHENTICODE_PROD_THUMBPRINTS
    $previousNodeEnv = $env:NODE_ENV
    try {
        $env:RELEASE_TRUST_MODE = $Mode
        $env:RELEASE_AUTHENTICODE_TEST_THUMBPRINTS = $Thumbprints
        $env:RELEASE_AUTHENTICODE_PROD_THUMBPRINTS = ""
        $env:NODE_ENV = $NodeEnv
        Push-Location $serverRoot
        try {
            $args = @(
                "ts-node", "--project", "tsconfig.json", "--transpile-only",
                "scripts/release-sign-authenticode.ts",
                "--package", $PackagePath,
                "--output", $OutputPath,
                "--key-id", $KeyId,
                "--keyring", (Join-Path $keyDir "release-keyring.json"),
                "--root-trust", (Join-Path $keyDir "root-trust.json"),
                "--private-key", (Join-Path $keyDir $PrivateKeyName),
                "--public-key", (Join-Path $keyDir $PublicKeyName)
            ) + $ExtraArguments
            return Invoke-Process $npx $args
        }
        finally {
            Pop-Location
        }
    }
    finally {
        if ($null -eq $previousMode) { Remove-Item Env:RELEASE_TRUST_MODE -ErrorAction SilentlyContinue }
        else { $env:RELEASE_TRUST_MODE = $previousMode }
        if ($null -eq $previousTest) { Remove-Item Env:RELEASE_AUTHENTICODE_TEST_THUMBPRINTS -ErrorAction SilentlyContinue }
        else { $env:RELEASE_AUTHENTICODE_TEST_THUMBPRINTS = $previousTest }
        if ($null -eq $previousProd) { Remove-Item Env:RELEASE_AUTHENTICODE_PROD_THUMBPRINTS -ErrorAction SilentlyContinue }
        else { $env:RELEASE_AUTHENTICODE_PROD_THUMBPRINTS = $previousProd }
        if ($null -eq $previousNodeEnv) { Remove-Item Env:NODE_ENV -ErrorAction SilentlyContinue }
        else { $env:NODE_ENV = $previousNodeEnv }
    }
}

try {
    Push-Location $serverRoot
    try {
        & $npx "ts-node" "--project" "tsconfig.json" "--transpile-only" "scripts/release-keygen.ts" "--out" $keyDir "--evidence-key-id" "release-test-2026-13" | Out-Null
        if ($LASTEXITCODE -ne 0) { throw "release-keygen failed with exit code $LASTEXITCODE" }
    }
    finally {
        Pop-Location
    }

    $source = Join-Path $WorkRoot "probe.cs"
    @"
public class T407Probe {
    public static int Main(string[] args) { return 0; }
}
"@ | Set-Content -LiteralPath $source -Encoding UTF8
    $compile = Invoke-Process $csc @("/nologo", "/out:$unsignedPath", $source)
    if ($compile.ExitCode -ne 0) { throw "probe compilation failed: $($compile.Output)" }

    Copy-Item -LiteralPath $systemSignedPath -Destination $validPath
    Copy-Item -LiteralPath $systemSignedPath -Destination $corruptPath
    $bytes = [System.IO.File]::ReadAllBytes($corruptPath)
    [System.IO.File]::WriteAllBytes($corruptPath, $bytes + [byte[]]@(0x00))
    $corruptStatus = (Get-AuthenticodeSignature -LiteralPath $corruptPath).Status
    Assert-True ($corruptStatus -ne "Valid") "corrupt copy still reports Valid: $corruptStatus"

    $unsigned = Invoke-EvidenceSigner $unsignedPath (Join-Path $WorkRoot "unsigned.json") $systemThumbprint
    $results.unsigned = [ordered]@{ exitCode = $unsigned.ExitCode; outputCreated = (Test-Path -LiteralPath (Join-Path $WorkRoot "unsigned.json")) }
    Assert-True ($unsigned.ExitCode -ne 0) "unsigned file unexpectedly produced evidence"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkRoot "unsigned.json"))) "unsigned evidence file exists"

    $unsignedForgedStatus = Invoke-EvidenceSigner $unsignedPath (Join-Path $WorkRoot "unsigned-forged-status.json") $systemThumbprint "test" "test" @("--status=valid")
    $results.unsignedForgedStatus = [ordered]@{ exitCode = $unsignedForgedStatus.ExitCode; outputCreated = (Test-Path -LiteralPath (Join-Path $WorkRoot "unsigned-forged-status.json")) }
    Assert-True ($unsignedForgedStatus.ExitCode -ne 0) "unsigned file with forged --status unexpectedly produced evidence"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkRoot "unsigned-forged-status.json"))) "unsigned forged status evidence exists"

    $unsignedForgedThumbprint = Invoke-EvidenceSigner $unsignedPath (Join-Path $WorkRoot "unsigned-forged-thumbprint.json") $systemThumbprint "test" "test" @("--thumbprint=$systemThumbprint")
    $results.unsignedForgedThumbprint = [ordered]@{ exitCode = $unsignedForgedThumbprint.ExitCode; outputCreated = (Test-Path -LiteralPath (Join-Path $WorkRoot "unsigned-forged-thumbprint.json")) }
    Assert-True ($unsignedForgedThumbprint.ExitCode -ne 0) "unsigned file with forged --thumbprint unexpectedly produced evidence"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkRoot "unsigned-forged-thumbprint.json"))) "unsigned forged thumbprint evidence exists"

    $corrupt = Invoke-EvidenceSigner $corruptPath (Join-Path $WorkRoot "corrupt.json") $systemThumbprint
    $results.corrupt = [ordered]@{ exitCode = $corrupt.ExitCode; authenticodeStatus = [string]$corruptStatus; outputCreated = (Test-Path -LiteralPath (Join-Path $WorkRoot "corrupt.json")) }
    Assert-True ($corrupt.ExitCode -ne 0) "corrupt signed file unexpectedly produced evidence"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkRoot "corrupt.json"))) "corrupt evidence file exists"

    $wrongCert = Invoke-EvidenceSigner $validPath (Join-Path $WorkRoot "wrong-cert.json") "0000000000000000000000000000000000000000"
    $results.wrongCertificate = [ordered]@{ exitCode = $wrongCert.ExitCode; outputCreated = (Test-Path -LiteralPath (Join-Path $WorkRoot "wrong-cert.json")) }
    Assert-True ($wrongCert.ExitCode -ne 0) "non-whitelisted signer unexpectedly produced evidence"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkRoot "wrong-cert.json"))) "non-whitelisted evidence file exists"

    $emptyWhitelist = Invoke-EvidenceSigner $validPath (Join-Path $WorkRoot "empty-whitelist.json") ""
    $results.emptyPublisherWhitelist = [ordered]@{ exitCode = $emptyWhitelist.ExitCode; outputCreated = (Test-Path -LiteralPath (Join-Path $WorkRoot "empty-whitelist.json")) }
    Assert-True ($emptyWhitelist.ExitCode -ne 0) "empty publisher whitelist was accepted"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkRoot "empty-whitelist.json"))) "empty whitelist evidence file exists"

    $forgedStatus = Invoke-EvidenceSigner $validPath (Join-Path $WorkRoot "forged-status.json") $systemThumbprint "test" "test" @("--status=valid")
    $results.forgedStatusArgument = [ordered]@{ exitCode = $forgedStatus.ExitCode; outputCreated = (Test-Path -LiteralPath (Join-Path $WorkRoot "forged-status.json")) }
    Assert-True ($forgedStatus.ExitCode -ne 0) "forged --status argument was accepted"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkRoot "forged-status.json"))) "forged status evidence file exists"

    $forgedThumbprint = Invoke-EvidenceSigner $validPath (Join-Path $WorkRoot "forged-thumbprint.json") $systemThumbprint "test" "test" @("--thumbprint=$systemThumbprint")
    $results.forgedThumbprintArgument = [ordered]@{ exitCode = $forgedThumbprint.ExitCode; outputCreated = (Test-Path -LiteralPath (Join-Path $WorkRoot "forged-thumbprint.json")) }
    Assert-True ($forgedThumbprint.ExitCode -ne 0) "forged --thumbprint argument was accepted"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkRoot "forged-thumbprint.json"))) "forged thumbprint evidence file exists"

    $productionTest = Invoke-EvidenceSigner $validPath (Join-Path $WorkRoot "production-test.json") $systemThumbprint "test" "production"
    $results.productionTestMode = [ordered]@{ exitCode = $productionTest.ExitCode; outputCreated = (Test-Path -LiteralPath (Join-Path $WorkRoot "production-test.json")) }
    Assert-True ($productionTest.ExitCode -ne 0) "production+test trust mode was accepted"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkRoot "production-test.json"))) "production+test evidence file exists"

    $testKeyringInProduction = Invoke-EvidenceSigner $validPath (Join-Path $WorkRoot "test-keyring-production.json") $systemThumbprint "prod" "test"
    $results.testKeyringInProduction = [ordered]@{ exitCode = $testKeyringInProduction.ExitCode; outputCreated = (Test-Path -LiteralPath (Join-Path $WorkRoot "test-keyring-production.json")) }
    Assert-True ($testKeyringInProduction.ExitCode -ne 0) "test keyring was accepted in production trust mode"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkRoot "test-keyring-production.json"))) "test keyring production evidence file exists"

    $metadataKey = Invoke-EvidenceSigner -PackagePath $validPath -OutputPath (Join-Path $WorkRoot "metadata-key.json") -Thumbprints $systemThumbprint -Mode "test" -NodeEnv "test" -KeyId "release-test-2026-12" -PrivateKeyName "metadata-private.pem" -PublicKeyName "metadata-public.pem"
    $results.metadataKeyImpersonation = [ordered]@{ exitCode = $metadataKey.ExitCode; outputCreated = (Test-Path -LiteralPath (Join-Path $WorkRoot "metadata-key.json")) }
    Assert-True ($metadataKey.ExitCode -ne 0) "metadata key was accepted as an evidence key"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $WorkRoot "metadata-key.json"))) "metadata key evidence file exists"

    $insideRepoOut = Join-Path $repoRoot "services\cloud\test\.t4-07-should-not-exist"
    Push-Location $serverRoot
    try {
        & $npx "ts-node" "--project" "tsconfig.json" "--transpile-only" "scripts/release-keygen.ts" "--out" $insideRepoOut 2>&1 | Out-Null
        $insideRepoExit = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
    $results.keyOutputInsideRepo = [ordered]@{ exitCode = $insideRepoExit; directoryCreated = (Test-Path -LiteralPath $insideRepoOut) }
    Assert-True ($insideRepoExit -ne 0) "release-keygen accepted a key output inside the repository"
    Assert-True (-not (Test-Path -LiteralPath $insideRepoOut)) "release-keygen created a key directory inside the repository"

    $existingKeyDir = Join-Path $WorkRoot "existing-keys"
    New-Item -ItemType Directory -Force -Path $existingKeyDir | Out-Null
    Push-Location $serverRoot
    try {
        & $npx "ts-node" "--project" "tsconfig.json" "--transpile-only" "scripts/release-keygen.ts" "--out" $existingKeyDir 2>&1 | Out-Null
        $existingKeyDirExit = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
    $results.existingKeyDirectory = [ordered]@{ exitCode = $existingKeyDirExit; privateKeyCreated = (Test-Path -LiteralPath (Join-Path $existingKeyDir "root-private.pem")) }
    Assert-True ($existingKeyDirExit -ne 0) "release-keygen reused an existing key directory"
    Assert-True (-not (Test-Path -LiteralPath (Join-Path $existingKeyDir "root-private.pem"))) "existing directory received a private key"

    # 真实 release-keygen 负例 1：专用父目录自身权限不合格。
    # 只使用本次新建的 self-bad-parent，且不修改任何现有目录的 ACL。
    $selfBadParent = Join-Path $WorkRoot "self-bad-parent"
    New-Item -ItemType Directory -Path $selfBadParent | Out-Null
    $selfBadKeyDir = Join-Path $selfBadParent "keys"
    Push-Location $serverRoot
    try {
        $selfBad = Invoke-Process $npx @(
            "ts-node", "--project", "tsconfig.json", "--transpile-only",
            "scripts/release-keygen.ts", "--out", $selfBadKeyDir
        )
    }
    finally {
        Pop-Location
    }
    $selfBadPrivateKeys = @(Get-ChildItem -LiteralPath $selfBadParent -Recurse -File -Filter "*-private.pem" -ErrorAction SilentlyContinue)
    $selfBadReason = [regex]::Match($selfBad.Output, "private directory [^\r\n]*").Value
    $selfBadReasonMatched = $selfBad.Output -match "inheritance is still enabled|access rules|owner SID|does not grant"
    $results.selfBadParent = [ordered]@{
        exitCode = $selfBad.ExitCode
        reason = $selfBadReason
        reasonMatched = $selfBadReasonMatched
        directoryCreated = (Test-Path -LiteralPath $selfBadKeyDir)
        privateKeyCount = $selfBadPrivateKeys.Count
    }
    Assert-True ($selfBad.ExitCode -ne 0) "release-keygen accepted a self-bad parent directory"
    Assert-True ($selfBadReasonMatched) "self-bad parent rejection did not match a permission reason: $($selfBad.Output)"
    Assert-True (-not (Test-Path -LiteralPath $selfBadKeyDir)) "release-keygen created a key directory under a self-bad parent"
    Assert-True ($selfBadPrivateKeys.Count -eq 0) "release-keygen wrote a private key under a self-bad parent"

    # 真实 release-keygen 负例 2：专用父目录合格，但它的上级目录不合格。
    # 只在本次新建的 bad-ancestor 上增加 Everyone，good-parent 保持受控。
    $badAncestor = Join-Path $WorkRoot "bad-ancestor"
    New-Item -ItemType Directory -Path $badAncestor | Out-Null
    & icacls $badAncestor /grant "*S-1-1-0:(OI)(CI)F" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw "failed to make bad ancestor" }
    try {
        $goodParentUnderBadAncestor = Join-Path $badAncestor "good-parent"
        New-Item -ItemType Directory -Path $goodParentUnderBadAncestor | Out-Null
        Push-Location $serverRoot
        try {
            & $npx "ts-node" "--project" "tsconfig.json" "--transpile-only" "scripts/windows-key-acl.ts" "--path" $goodParentUnderBadAncestor | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "good parent ACL hardening failed" }
            $ancestorBadKeyDir = Join-Path $goodParentUnderBadAncestor "keys"
            $ancestorBad = Invoke-Process $npx @(
                "ts-node", "--project", "tsconfig.json", "--transpile-only",
                "scripts/release-keygen.ts", "--out", $ancestorBadKeyDir
            )
        }
        finally {
            Pop-Location
        }
        $ancestorBadPrivateKeys = @(Get-ChildItem -LiteralPath $goodParentUnderBadAncestor -Recurse -File -Filter "*-private.pem" -ErrorAction SilentlyContinue)
        $ancestorBadReason = [regex]::Match($ancestorBad.Output, "private directory [^\r\n]*").Value
        $ancestorBadReasonMatched = $ancestorBad.Output -match "ancestor grants replacement rights"
        $results.badAncestor = [ordered]@{
            exitCode = $ancestorBad.ExitCode
            reason = $ancestorBadReason
            reasonMatched = $ancestorBadReasonMatched
            directoryCreated = (Test-Path -LiteralPath $ancestorBadKeyDir)
            privateKeyCount = $ancestorBadPrivateKeys.Count
        }
        Assert-True ($ancestorBad.ExitCode -ne 0) "release-keygen accepted a bad ancestor directory"
        Assert-True ($ancestorBadReasonMatched) "bad ancestor rejection did not match ancestor replacement reason: $($ancestorBad.Output)"
        Assert-True (-not (Test-Path -LiteralPath $ancestorBadKeyDir)) "release-keygen created a key directory under a bad ancestor"
        Assert-True ($ancestorBadPrivateKeys.Count -eq 0) "release-keygen wrote a private key under a bad ancestor"
    }
    finally {
        & icacls $badAncestor /remove "*S-1-1-0" | Out-Null
    }

    $valid = Invoke-EvidenceSigner $validPath $evidencePath $systemThumbprint
    $results.valid = [ordered]@{ exitCode = $valid.ExitCode; outputCreated = (Test-Path -LiteralPath $evidencePath) }
    Assert-True ($valid.ExitCode -eq 0) "valid signed file failed to produce evidence: $($valid.Output)"
    Assert-True (Test-Path -LiteralPath $evidencePath) "valid evidence file is missing"
    $evidence = Get-Content -LiteralPath $evidencePath -Raw -Encoding UTF8 | ConvertFrom-Json
    $validHash = (Get-FileHash -LiteralPath $validPath -Algorithm SHA256).Hash.ToLowerInvariant()
    Assert-True ($evidence.status -eq "valid") "evidence status is not valid"
    Assert-True ($evidence.signerThumbprint -eq $systemThumbprint) "evidence thumbprint does not match Windows result"
    Assert-True ($evidence.signerSubject -eq $systemSignature.SignerCertificate.Subject) "evidence subject does not match Windows result"
    Assert-True ($evidence.timestamped -eq ($null -ne $systemSignature.TimeStamperCertificate)) "evidence timestamped flag does not match Windows result"
    Assert-True ($evidence.packageSha256 -eq $validHash) "evidence package hash mismatch"
    Assert-True ([long]$evidence.packageSize -eq (Get-Item -LiteralPath $validPath).Length) "evidence package size mismatch"

    Copy-Item -LiteralPath $validPath -Destination (Join-Path $WorkRoot "bounding-source.exe")
    $binding = Invoke-EvidenceSigner (Join-Path $WorkRoot "bounding-source.exe") $bindingEvidencePath $systemThumbprint
    if ($binding.ExitCode -ne 0) { throw "binding evidence generation failed: $($binding.Output)" }
    $boundingCopy = Join-Path $WorkRoot "bounding-replaced.exe"
    Copy-Item -LiteralPath (Join-Path $WorkRoot "bounding-source.exe") -Destination $boundingCopy
    Copy-Item -LiteralPath $bindingEvidencePath -Destination (Join-Path $WorkRoot "binding-evidence.json")
    $replacementBytes = [System.IO.File]::ReadAllBytes($boundingCopy)
    [System.IO.File]::WriteAllBytes($boundingCopy, $replacementBytes + [byte[]]@(0x00))
    Push-Location $serverRoot
    try {
        & $npx "ts-node" "--project" "tsconfig.json" "--transpile-only" "scripts/release-assert-authenticode-binding.ts" "--evidence" (Join-Path $WorkRoot "binding-evidence.json") "--package" $boundingCopy 2>&1 | Out-Null
        $bindingExit = $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
    $results.replacedFile = [ordered]@{ bindingExitCode = $bindingExit }
    Assert-True ($bindingExit -ne 0) "replaced package unexpectedly passed evidence binding"

    $privateKeyNames = @("root-private.pem", "metadata-private.pem", "manifest-private.pem", "authenticode-private.pem")
    $privateKeyAcls = foreach ($name in $privateKeyNames) {
        $acl = Get-Acl -LiteralPath (Join-Path $keyDir $name)
        [ordered]@{
            name = $name
            owner = $acl.Owner
            protected = $acl.AreAccessRulesProtected
            ruleCount = @($acl.Access).Count
            identity = @($acl.Access)[0].IdentityReference.Value
            rights = @($acl.Access)[0].FileSystemRights.ToString()
        }
    }
    foreach ($entry in $privateKeyAcls) {
        Assert-True ($entry.protected) "private key $($entry.name) ACL inheritance is not disabled"
        Assert-True ($entry.ruleCount -eq 1) "private key $($entry.name) has $($entry.ruleCount) ACL rules"
        Assert-True ($entry.identity -eq "YP01\Administrator") "private key $($entry.name) ACL identity is $($entry.identity)"
        Assert-True ($entry.rights -eq "FullControl") "private key $($entry.name) rights are $($entry.rights)"
    }
    $results.keyDirectory = [ordered]@{
        path = $keyDir
        directoryProtected = (Get-Acl -LiteralPath $keyDir).AreAccessRulesProtected
        directoryRuleCount = @((Get-Acl -LiteralPath $keyDir).Access).Count
        privateKeyProtected = (Get-Acl -LiteralPath (Join-Path $keyDir "authenticode-private.pem")).AreAccessRulesProtected
        privateKeyRuleCount = @((Get-Acl -LiteralPath (Join-Path $keyDir "authenticode-private.pem")).Access).Count
        privateKeyIdentity = @((Get-Acl -LiteralPath (Join-Path $keyDir "authenticode-private.pem")).Access)[0].IdentityReference.Value
        privateKeys = $privateKeyAcls
    }
    $results.systemSigner = [ordered]@{
        file = $systemSignedPath
        status = [string]$systemSignature.Status
        thumbprint = $systemThumbprint
        subject = [string]$systemSignature.SignerCertificate.Subject
        timestamped = ($null -ne $systemSignature.TimeStamperCertificate)
    }
    $results | ConvertTo-Json -Depth 6 | Tee-Object -FilePath $logPath
    Write-Output "AUTHENTICODE_REAL_TESTS_OK"
    exit 0
}
catch {
    $_.Exception.Message | Tee-Object -FilePath $logPath
    exit 1
}
