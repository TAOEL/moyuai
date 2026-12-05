#!/usr/bin/env node
/*
 * 生成首装 bootstrap 模块与模块信任材料（本地/测试发布链使用）。
 *
 * 为什么单独做：Invoke-MoyuPackage.ps1 需要 Payload/module 与 Trust 资产，
 * 但这两类资产依赖私钥，不能提交进 Git。本脚本只在构建机生成：
 *   - 公开发布区：Payload/module/*、Trust/*
 *   - 私钥区：private/*.pem（绝不复制进发布包）
 *
 * 重复构建时会复用 private 下的密钥，保证同一构建机的根公钥稳定；
 * 删除 private 后重新生成会得到新的测试根，已安装旧包不会自动信任新根。
 */
import crypto from "node:crypto";
import fs from "node:fs";
import path from "node:path";
import process from "node:process";
import { pathToFileURL } from "node:url";

export const MANIFEST_HEADER = "MOYU-MODULE-MANIFEST-V1";
export const KEYRING_HEADER = "MOYU-MODULE-KEYRING-V1";
export const ALGORITHM = "RSA-PSS-SHA256";
export const MANIFEST_SCHEMA = "moyu.module.manifest.v1";
export const KEYRING_SCHEMA = "moyu.module.keyring.v1";
export const CACHE_SCHEMA = "moyu.module.keyring-cache.v1";

export function utcSecond(date = new Date()) {
  return date.toISOString().replace(/\.\d{3}Z$/, "Z");
}

export function sha256Hex(bytes) {
  return crypto.createHash("sha256").update(bytes).digest("hex");
}

export function sha256Base64Url(bytes) {
  return crypto.createHash("sha256").update(bytes).digest("base64url");
}

export function spkiBase64Url(publicKey) {
  return publicKey.export({ format: "der", type: "spki" }).toString("base64url");
}

export function publicKeyFingerprint(publicKey) {
  return sha256Base64Url(publicKey.export({ format: "der", type: "spki" }));
}

export function canonicalizeManifest(manifest) {
  const host = manifest.hostCompatibility;
  const lines = [
    MANIFEST_HEADER,
    `schema=${manifest.schema}`,
    `moduleId=${manifest.moduleId}`,
    `version=${manifest.version}`,
    `host=${host.host}`,
    `minHostVersion=${host.minHostVersion}`,
    `minBridgeVersion=${host.minBridgeVersion}`,
    `platform=${host.platform}`,
    `arch=${host.arch}`,
    `packageFormat=${manifest.packageFormat}`,
    `packageHash=${manifest.packageHash}`,
    `packageSize=${manifest.packageSize}`,
    `signedAt=${manifest.signedAt}`,
    `algorithm=${manifest.algorithm}`,
    `keyId=${manifest.keyId}`,
  ];
  return Buffer.from(lines.join("\n") + "\n", "utf8");
}

export function canonicalizeKeyring(keyring) {
  const sorted = [...keyring.keys].sort((left, right) => left.keyId.localeCompare(right.keyId, "en"));
  const lines = [
    KEYRING_HEADER,
    `schema=${keyring.schema}`,
    `version=${keyring.version}`,
    `generatedAt=${keyring.generatedAt}`,
    `rootKeyId=${keyring.rootKeyId}`,
  ];
  for (const key of sorted) {
    lines.push(
      `key=${[
        key.keyId,
        key.algorithm,
        key.publicKeySpki,
        key.fingerprint,
        key.status,
        key.validFrom,
        key.validTo,
        key.revokedAt ?? "-",
        key.revokedReason ?? "-",
      ].join("|")}`,
    );
  }
  return Buffer.from(lines.join("\n") + "\n", "utf8");
}

export function signPss(privateKey, data) {
  return crypto.sign("sha256", data, {
    key: privateKey,
    padding: crypto.constants.RSA_PKCS1_PSS_PADDING,
    saltLength: 32,
  });
}

export function verifyPss(publicKey, data, signature) {
  return crypto.verify(
    "sha256",
    data,
    {
      key: publicKey,
      padding: crypto.constants.RSA_PKCS1_PSS_PADDING,
      saltLength: 32,
    },
    signature,
  );
}

function crc32Table() {
  const table = new Uint32Array(256);
  for (let index = 0; index < 256; index += 1) {
    let value = index;
    for (let bit = 0; bit < 8; bit += 1) {
      value = value & 1 ? 0xedb88320 ^ (value >>> 1) : value >>> 1;
    }
    table[index] = value >>> 0;
  }
  return table;
}

const CRC_TABLE = crc32Table();

function crc32(bytes) {
  let crc = 0xffffffff;
  for (const byte of bytes) {
    crc = CRC_TABLE[(crc ^ byte) & 0xff] ^ (crc >>> 8);
  }
  return (crc ^ 0xffffffff) >>> 0;
}

// 只使用 store（不压缩）的 ZIP，避免引入第三方依赖；System.IO.Compression
// 和 ModulePackageIndex 都能直接读取。UTF-8 文件名标志位用于中文资源路径。
export function buildZip(entries) {
  if (!Array.isArray(entries) || entries.length === 0) {
    throw new Error("zip needs at least one entry");
  }
  const localParts = [];
  const centralParts = [];
  let offset = 0;
  for (const entry of entries) {
    const name = Buffer.from(entry.name.replace(/\\/g, "/"), "utf8");
    const data = Buffer.isBuffer(entry.bytes) ? entry.bytes : Buffer.from(entry.bytes);
    const checksum = crc32(data);
    const local = Buffer.alloc(30);
    local.writeUInt32LE(0x04034b50, 0);
    local.writeUInt16LE(20, 4);
    local.writeUInt16LE(0x0800, 6);
    local.writeUInt16LE(0, 8);
    local.writeUInt16LE(0, 10);
    local.writeUInt16LE(0, 12);
    local.writeUInt32LE(checksum, 14);
    local.writeUInt32LE(data.length, 18);
    local.writeUInt32LE(data.length, 22);
    local.writeUInt16LE(name.length, 26);
    local.writeUInt16LE(0, 28);
    localParts.push(local, name, data);

    const central = Buffer.alloc(46);
    central.writeUInt32LE(0x02014b50, 0);
    central.writeUInt16LE(20, 4);
    central.writeUInt16LE(20, 6);
    central.writeUInt16LE(0x0800, 8);
    central.writeUInt16LE(0, 10);
    central.writeUInt16LE(0, 12);
    central.writeUInt16LE(0, 14);
    central.writeUInt32LE(checksum, 16);
    central.writeUInt32LE(data.length, 20);
    central.writeUInt32LE(data.length, 24);
    central.writeUInt16LE(name.length, 28);
    central.writeUInt16LE(0, 30);
    central.writeUInt16LE(0, 32);
    central.writeUInt16LE(0, 34);
    central.writeUInt16LE(0, 36);
    central.writeUInt32LE(0, 38);
    central.writeUInt32LE(offset, 42);
    centralParts.push(central, name);
    offset += local.length + name.length + data.length;
  }
  const centralSize = centralParts.reduce((sum, part) => sum + part.length, 0);
  const end = Buffer.alloc(22);
  end.writeUInt32LE(0x06054b50, 0);
  end.writeUInt16LE(0, 4);
  end.writeUInt16LE(0, 6);
  end.writeUInt16LE(entries.length, 8);
  end.writeUInt16LE(entries.length, 10);
  end.writeUInt32LE(centralSize, 12);
  end.writeUInt32LE(offset, 16);
  end.writeUInt16LE(0, 20);
  return Buffer.concat([...localParts, ...centralParts, end]);
}

export function collectHostFiles(hostDir) {
  const root = path.resolve(hostDir);
  if (!fs.existsSync(root) || !fs.statSync(root).isDirectory()) {
    throw new Error(`host directory does not exist: ${root}`);
  }
  const files = [];
  const walk = (directory) => {
    for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
      const fullPath = path.join(directory, entry.name);
      if (entry.isDirectory()) {
        walk(fullPath);
      } else if (entry.isFile()) {
        const relative = path.relative(root, fullPath).replace(/\\/g, "/");
        // PDB 只用于本地调试，不进入客户包；其余文件原样保留，避免依赖漏带。
        if (!relative.toLowerCase().endsWith(".pdb")) {
          files.push({ name: relative, bytes: fs.readFileSync(fullPath) });
        }
      }
    }
  };
  walk(root);
  files.sort((left, right) => left.name.localeCompare(right.name, "en"));
  if (!files.some((file) => file.name === "Moyu.Cdr.Host.dll")) {
    throw new Error("Moyu.Cdr.Host.dll is missing from host directory");
  }
  return files;
}

function loadOrCreatePrivateKey(privateKeyPath, modulusLength, label) {
  if (fs.existsSync(privateKeyPath)) {
    return crypto.createPrivateKey(fs.readFileSync(privateKeyPath, "utf8"));
  }
  const pair = crypto.generateKeyPairSync("rsa", { modulusLength });
  const privatePem = pair.privateKey.export({ format: "pem", type: "pkcs8" }).toString();
  fs.mkdirSync(path.dirname(privateKeyPath), { recursive: true });
  fs.writeFileSync(privateKeyPath, privatePem, { mode: 0o600, encoding: "utf8" });
  process.stderr.write(`generated ${label} private key: ${privateKeyPath}\n`);
  return pair.privateKey;
}

function writeJson(filePath, value) {
  fs.mkdirSync(path.dirname(filePath), { recursive: true });
  fs.writeFileSync(filePath, `${JSON.stringify(value, null, 2)}\n`, "utf8");
}

export function createModuleTrustAssets(options) {
  const hostDir = path.resolve(options.hostDir);
  const outDir = path.resolve(options.outDir);
  const version = String(options.version ?? "").trim();
  if (!/^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/.test(version)) {
    throw new Error("version must be semver, for example 0.1.7");
  }
  const keyId = String(options.keyId ?? "release-2026-12").trim();
  if (!/^release-\d{4}-\d{2}$/.test(keyId)) {
    throw new Error("keyId must match release-YYYY-MM");
  }
  const rootKeyId = String(options.rootKeyId ?? "root-2026").trim();
  if (!/^root-\d{4}$/.test(rootKeyId)) {
    throw new Error("rootKeyId must match root-YYYY");
  }
  const moduleId = String(options.moduleId ?? "moyu.cdr.host").trim();
  if (!/^[a-z][a-z0-9_.-]{2,63}$/.test(moduleId)) {
    throw new Error("moduleId is invalid");
  }

  const now = options.now instanceof Date ? options.now : new Date();
  const signedAt = utcSecond(now);
  const validFrom = utcSecond(new Date(now.getTime() - 24 * 3600 * 1000));
  const validTo = utcSecond(new Date(now.getTime() + 730 * 24 * 3600 * 1000));

  const privateDir = path.join(outDir, "private");
  const payloadDir = path.join(outDir, "Payload", "module");
  const trustDir = path.join(outDir, "Trust");
  fs.mkdirSync(privateDir, { recursive: true });
  fs.mkdirSync(payloadDir, { recursive: true });
  fs.mkdirSync(trustDir, { recursive: true });

  const rootPrivate = loadOrCreatePrivateKey(path.join(privateDir, "root-private.pem"), 4096, "module root");
  const releasePrivate = loadOrCreatePrivateKey(path.join(privateDir, "release-private.pem"), 3072, "module release");
  const rootPublic = crypto.createPublicKey(rootPrivate);
  const releasePublic = crypto.createPublicKey(releasePrivate);

  const hostFiles = collectHostFiles(hostDir);
  const packageBytes = buildZip(hostFiles);
  const packagePath = path.join(payloadDir, "package.zip");
  fs.writeFileSync(packagePath, packageBytes);

  const releaseKey = {
    keyId,
    algorithm: ALGORITHM,
    publicKeySpki: spkiBase64Url(releasePublic),
    fingerprint: publicKeyFingerprint(releasePublic),
    status: "active",
    validFrom,
    validTo,
    revokedAt: null,
    revokedReason: null,
  };

  const keyring = {
    schema: KEYRING_SCHEMA,
    version: 1,
    generatedAt: signedAt,
    rootKeyId,
    keys: [releaseKey],
    rootSignature: {
      keyId: rootKeyId,
      algorithm: ALGORITHM,
      value: "",
    },
  };
  keyring.rootSignature.value = signPss(rootPrivate, canonicalizeKeyring(keyring)).toString("base64url");
  if (!verifyPss(rootPublic, canonicalizeKeyring(keyring), Buffer.from(keyring.rootSignature.value, "base64url"))) {
    throw new Error("generated keyring root signature failed self-check");
  }

  const manifest = {
    schema: MANIFEST_SCHEMA,
    moduleId,
    version,
    hostCompatibility: {
      host: "cdr",
      minHostVersion: String(options.minHostVersion ?? "0.1.0"),
      minBridgeVersion: String(options.minBridgeVersion ?? "0.1.0"),
      platform: "windows",
      arch: "x64",
    },
    packageFormat: "zip",
    packageHash: sha256Hex(packageBytes),
    packageSize: packageBytes.length,
    signedAt,
    algorithm: ALGORITHM,
    keyId,
    signature: "",
  };
  manifest.signature = signPss(releasePrivate, canonicalizeManifest(manifest)).toString("base64url");
  if (!verifyPss(releasePublic, canonicalizeManifest(manifest), Buffer.from(manifest.signature, "base64url"))) {
    throw new Error("generated module manifest signature failed self-check");
  }

  const keyringPath = path.join(trustDir, "keyring.json");
  const rootKeysPath = path.join(trustDir, "root-keys.json");
  const cachePath = path.join(trustDir, "keyring-cache.json");
  writeJson(keyringPath, keyring);
  writeJson(rootKeysPath, {
    [rootKeyId]: rootPublic.export({ format: "pem", type: "spki" }).toString(),
  });
  writeJson(cachePath, {
    schema: CACHE_SCHEMA,
    fetchedAt: signedAt,
    lastSeenAt: signedAt,
    keyringVersion: keyring.version,
    keyringJson: JSON.stringify(keyring),
    generatedAt: signedAt,
    keyringFingerprint: sha256Hex(canonicalizeKeyring(keyring)),
  });
  writeJson(path.join(payloadDir, "module.manifest.json"), manifest);

  // 公开发布区不能出现任何私钥；这里在写完后主动扫一遍，避免未来改动误复制。
  for (const file of [...walkFiles(payloadDir), ...walkFiles(trustDir)]) {
    const text = fs.readFileSync(file, "utf8");
    if (text.includes("PRIVATE KEY")) {
      throw new Error(`public release asset contains private key material: ${file}`);
    }
  }

  return {
    outDir,
    payloadDir,
    trustDir,
    privateDir,
    packagePath,
    packageSha256: sha256Hex(packageBytes),
    packageSize: packageBytes.length,
    moduleManifestPath: path.join(payloadDir, "module.manifest.json"),
    keyringPath,
    rootKeysPath,
    cachePath,
    keyId,
    rootKeyId,
    moduleId,
    version,
    fileCount: hostFiles.length,
  };
}

function walkFiles(directory) {
  const files = [];
  for (const entry of fs.readdirSync(directory, { withFileTypes: true })) {
    const fullPath = path.join(directory, entry.name);
    if (entry.isDirectory()) files.push(...walkFiles(fullPath));
    else if (entry.isFile()) files.push(fullPath);
  }
  return files;
}

function parseArgs(argv) {
  const values = { force: false };
  for (let index = 0; index < argv.length; index += 1) {
    const token = argv[index];
    if (token === "--force") {
      values.force = true;
      continue;
    }
    if (!token.startsWith("--")) throw new Error(`unknown argument: ${token}`);
    const key = token.slice(2);
    const value = argv[index + 1];
    if (!value || value.startsWith("--")) throw new Error(`missing value for --${key}`);
    values[key] = value;
    index += 1;
  }
  return values;
}

function main() {
  const args = parseArgs(process.argv.slice(2));
  if (!args["host-dir"]) throw new Error("missing --host-dir");
  if (!args.out) throw new Error("missing --out");
  if (!args.version) throw new Error("missing --version");
  const result = createModuleTrustAssets({
    hostDir: args["host-dir"],
    outDir: args.out,
    version: args.version,
    keyId: args["key-id"],
    rootKeyId: args["root-key-id"],
    moduleId: args["module-id"],
    minHostVersion: args["min-host-version"],
    minBridgeVersion: args["min-bridge-version"],
  });
  process.stdout.write(`${JSON.stringify({ ok: true, ...result }, null, 2)}\n`);
}

if (process.argv[1] && import.meta.url === pathToFileURL(path.resolve(process.argv[1])).href) {
  try {
    main();
  } catch (error) {
    process.stderr.write(`${error instanceof Error ? error.message : String(error)}\n`);
    process.exit(1);
  }
}
