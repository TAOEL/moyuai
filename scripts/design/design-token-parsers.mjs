/*
 * T4-05 只读解析器。
 *
 * 为什么不用大型依赖：本任务只需要从 CSS/XAML/生成的 TS 里取出“已登记令牌”
 * 的实际值，并统计同名声明次数；用轻量正则即可，避免为静态校验引入 AST 框架。
 */

function lineOf(source, index) {
  return source.slice(0, index).split("\n").length;
}

function stripCssComments(source) {
  return source.replace(/\/\*[\s\S]*?\*\//g, "");
}

function stripXamlComments(source) {
  return source.replace(/<!--[\s\S]*?-->/g, "");
}

function normalizeValue(value) {
  return String(value).trim().replace(/\s+/g, " ").toLowerCase();
}

/**
 * 返回 { name: [{value,line}] }，只收集调用方明确传入的 CSS 变量名。
 * 这样不会把页面里无关的自定义属性误判成品牌令牌。
 */
export function parseCssDeclarations(source, names) {
  const clean = stripCssComments(source);
  const wanted = new Set(names);
  const result = new Map();
  const pattern = /(--[A-Za-z0-9_-]+)\s*:\s*([^;{}]+);/g;
  let match;
  while ((match = pattern.exec(clean)) !== null) {
    const name = match[1];
    if (!wanted.has(name)) continue;
    if (!result.has(name)) result.set(name, []);
    result.get(name).push({ value: match[2].trim(), line: lineOf(clean, match.index) });
  }
  return result;
}

/**
 * 返回 { key: [{value,line}] }，只收集调用方传入的 XAML 资源键。
 * 同时识别 SolidColorBrush 的 Color 和 System:Double/CornerRadius 的文本值。
 */
export function parseXamlResources(source, keys) {
  const clean = stripXamlComments(source);
  const wanted = new Set(keys);
  const result = new Map();
  const keyPattern = /x:Key\s*=\s*"([^"]+)"/g;
  let match;
  while ((match = keyPattern.exec(clean)) !== null) {
    const key = match[1];
    if (!wanted.has(key)) continue;
    if (!result.has(key)) result.set(key, []);
  }

  for (const key of wanted) {
    const entries = result.get(key) ?? [];
    const escaped = key.replace(/[.*+?^${}()|[\]\\]/g, "\\$&");
    const tagPattern = new RegExp(`<[^>]*x:Key\\s*=\\s*"${escaped}"[^>]*>`, "g");
    let tag;
    while ((tag = tagPattern.exec(clean)) !== null) {
      const tagText = tag[0];
      const color = /Color\s*=\s*"([^"]*)"/.exec(tagText);
      let value = color?.[1] ?? "";
      if (!color) {
        // CornerRadius / System:Double 是元素文本，不是属性。
        const after = clean.slice(tagPattern.lastIndex, tagPattern.lastIndex + 64);
        const text = /^([^<]*)</.exec(after);
        value = text?.[1]?.trim() ?? "";
      }
      entries.push({ value, line: lineOf(clean, tag.index) });
    }
    result.set(key, entries);
  }

  return result;
}

/**
 * 从生成脚本产出的 TS 中取出 designTokens 对象并 JSON.parse。
 * 生成文件是 JSON 兼容对象，因此不需要额外依赖。
 */
export function parseGeneratedTokens(source) {
  const match = /export\s+const\s+designTokens\s*=\s*(\{[\s\S]*?\})\s*as\s+const\s*;/.exec(source);
  if (!match) throw new Error("Admin generated TS: designTokens object not found");
  return JSON.parse(match[1]);
}

export function assertSingleCssValue(source, name, expected, label) {
  const declarations = parseCssDeclarations(source, [name]).get(name) ?? [];
  if (declarations.length === 0) throw new Error(`${label}: missing ${name}`);
  if (declarations.length > 1) {
    throw new Error(`${label}: duplicate declaration ${name} at lines ${declarations.map((item) => item.line).join(", ")}`);
  }
  if (normalizeValue(declarations[0].value) !== normalizeValue(expected)) {
    throw new Error(`${label}: ${name} must be ${expected}, got ${declarations[0].value}`);
  }
}

export function assertSingleXamlValue(source, key, expected, kind, label) {
  const resources = parseXamlResources(source, [key]).get(key) ?? [];
  if (resources.length === 0) throw new Error(`${label}: missing ${key}`);
  if (resources.length > 1) {
    throw new Error(`${label}: duplicate resource ${key} at lines ${resources.map((item) => item.line).join(", ")}`);
  }
  if (normalizeValue(resources[0].value) !== normalizeValue(expected)) {
    throw new Error(`${label}: ${key} must be ${expected}, got ${resources[0].value}`);
  }
  if (kind === "number" && !/^\d+(?:\.\d+)?$/.test(resources[0].value)) {
    throw new Error(`${label}: ${key} must be numeric, got ${resources[0].value}`);
  }
}

export function assertNoDuplicateKeys(source, keys, label) {
  const resources = parseXamlResources(source, keys);
  for (const key of keys) {
    const entries = resources.get(key) ?? [];
    if (entries.length > 1) {
      throw new Error(`${label}: duplicate resource ${key} at lines ${entries.map((item) => item.line).join(", ")}`);
    }
  }
}

export function deepEqual(actual, expected) {
  return JSON.stringify(actual) === JSON.stringify(expected);
}
