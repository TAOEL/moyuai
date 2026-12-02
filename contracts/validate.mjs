import { readFile, readdir } from "node:fs/promises";
import path from "node:path";
import { fileURLToPath } from "node:url";

const root = path.resolve(path.dirname(fileURLToPath(import.meta.url)), "..");
const contractPath = path.join(root, "contracts", "bridge.v1.json");
// T4-02 历史校验：只核对 legacy/DesignStudio.Cdr2024 的 React/BridgeRouter 快照，
// 不参与 clients/cdr 现役 WPF 工程的活动构建与验收；现役云端路径见
// contracts/validate-cdr-cloud.mjs。禁止把本脚本的 PASS 当成现役 CDR 已验收。
const srcRoot = path.join(root, "legacy", "src", "DesignStudio.Cdr2024");
const failures = [];

function fail(message) {
  failures.push(message);
}

async function loadJson(file) {
  return JSON.parse(await readFile(file, "utf8"));
}

function typeMatches(value, type) {
  if (type === "null") return value === null;
  if (type === "array") return Array.isArray(value);
  if (type === "object") return value !== null && typeof value === "object" && !Array.isArray(value);
  if (type === "integer") return Number.isInteger(value);
  if (type === "number") return typeof value === "number" && Number.isFinite(value);
  return typeof value === type;
}

function validate(value, schema, contract, where) {
  if (schema === true || schema === undefined || schema === null) return;
  if (schema.$ref) {
    const ref = schema.$ref.replace("#/definitions/", "");
    const target = contract.definitions?.[ref];
    if (!target) {
      fail(`${where}: missing definition ${ref}`);
      return;
    }
    validate(value, target, contract, where);
    return;
  }
  if (schema.anyOf) {
    const candidates = schema.anyOf.map((candidate, index) => {
      const local = [];
      const before = failures.length;
      validate(value, candidate, contract, `${where}.anyOf[${index}]`);
      local.push(...failures.slice(before));
      failures.length = before;
      return local;
    });
    if (!candidates.some((errors) => errors.length === 0)) {
      fail(`${where}: no anyOf branch matched`);
    }
    return;
  }
  if (schema.const !== undefined && value !== schema.const) {
    fail(`${where}: expected const ${JSON.stringify(schema.const)}, got ${JSON.stringify(value)}`);
  }
  if (schema.enum && !schema.enum.includes(value)) {
    fail(`${where}: expected one of ${schema.enum.join(", ")}, got ${JSON.stringify(value)}`);
  }
  if (schema.type) {
    const types = Array.isArray(schema.type) ? schema.type : [schema.type];
    if (!types.some((type) => typeMatches(value, type))) {
      fail(`${where}: expected type ${types.join("|")}, got ${value === null ? "null" : typeof value}`);
      return;
    }
  }
  if (typeof value === "string") {
    if (schema.minLength !== undefined && value.length < schema.minLength) {
      fail(`${where}: string shorter than ${schema.minLength}`);
    }
    if (schema.maxLength !== undefined && value.length > schema.maxLength) {
      fail(`${where}: string longer than ${schema.maxLength}`);
    }
    if (schema.pattern && !new RegExp(schema.pattern).test(value)) {
      fail(`${where}: string does not match ${schema.pattern}`);
    }
  }
  if (typeof value === "number") {
    if (schema.minimum !== undefined && value < schema.minimum) fail(`${where}: below minimum ${schema.minimum}`);
    if (schema.exclusiveMinimum !== undefined && value <= schema.exclusiveMinimum) {
      fail(`${where}: not greater than ${schema.exclusiveMinimum}`);
    }
  }
  if (schema.required && value && typeof value === "object") {
    for (const key of schema.required) {
      if (!(key in value)) fail(`${where}: missing required field ${key}`);
    }
  }
  if (schema.properties && value && typeof value === "object") {
    for (const [key, child] of Object.entries(schema.properties)) {
      if (key in value) validate(value[key], child, contract, `${where}.${key}`);
    }
  }
  if (schema.items && Array.isArray(value)) {
    value.forEach((item, index) => validate(item, schema.items, contract, `${where}[${index}]`));
  }
}

function validateRequest(request, contract, file) {
  if (!request || typeof request !== "object") {
    fail(`${file}: request is not an object`);
    return;
  }
  for (const key of contract.requestEnvelope.required) {
    if (!(key in request)) fail(`${file}: missing request field ${key}`);
  }
  if (request.protocolVersion !== "1") fail(`${file}: protocolVersion must be 1`);
  if (typeof request.requestId !== "string" || request.requestId.length < 1 || request.requestId.length > 80) {
    fail(`${file}: invalid requestId`);
  }
  if (typeof request.command !== "string") fail(`${file}: command must be a string`);
  const command = contract.commands[request.command];
  if (!command) {
    fail(`${file}: unknown command ${request.command}`);
    return;
  }
  if (request.command === "bridge.hello") {
    if (request.hostSessionId !== null) fail(`${file}: hello hostSessionId must be null`);
  } else if (typeof request.hostSessionId !== "string" || !request.hostSessionId) {
    fail(`${file}: non-hello request needs hostSessionId`);
  }
  if (!request.payload || typeof request.payload !== "object" || Array.isArray(request.payload)) {
    fail(`${file}: payload must be an object`);
    return;
  }
  const required = command.payload?.required ?? {};
  for (const key of Object.keys(required)) {
    if (!(key in request.payload)) fail(`${file}: missing payload field ${key}`);
  }
  for (const [key, schema] of Object.entries(required)) {
    if (key in request.payload) validate(request.payload[key], schema, contract, `${file}.payload.${key}`);
  }
  if (request.command === "host.modifySelection") {
    const keys = ["width", "height", "deltaX", "deltaY"];
    if (!keys.some((key) => key in request.payload)) {
      fail(`${file}: modifySelection needs at least one of width/height/deltaX/deltaY`);
    }
  }
  if (request.command === "text.fitSize") {
    const hasContainer = "containerShapeId" in request.payload;
    const hasBox = "width" in request.payload && "height" in request.payload;
    if (!hasContainer && !hasBox) {
      fail(`${file}: fitSize needs containerShapeId or both width and height`);
    }
  }
}

function validateResponse(response, contract, file, command) {
  if (!response || typeof response !== "object") {
    fail(`${file}: response is not an object`);
    return;
  }
  for (const key of contract.responseEnvelope.required) {
    if (!(key in response)) fail(`${file}: missing response field ${key}`);
  }
  if (response.type !== "response") fail(`${file}: type must be response`);
  if (typeof response.requestId !== "string") fail(`${file}: requestId must be a string`);
  if (typeof response.ok !== "boolean") fail(`${file}: ok must be boolean`);
  if (typeof response.hostSessionId !== "string") fail(`${file}: hostSessionId must be a string`);

  if (response.ok) {
    if (!("data" in response) || typeof response.data !== "object" || response.data === null) {
      fail(`${file}: ok response needs data object`);
      return;
    }
    const resultName = command ? contract.commands[command]?.result : null;
    if (!resultName) {
      fail(`${file}: manifest command ${command ?? "<missing>"} has no result mapping`);
      return;
    }
    const schema = contract.definitions[resultName];
    if (schema) validate(response.data, schema, contract, `${file}.data`);
    else fail(`${file}: missing result definition ${resultName}`);
  } else {
    if (!response.error || typeof response.error !== "object") {
      fail(`${file}: failed response needs error`);
      return;
    }
    if (!contract.errors.includes(response.error.code)) {
      fail(`${file}: unregistered error code ${response.error.code}`);
    }
    validate(response.error, contract.definitions.error, contract, `${file}.error`);
  }
}

function validateEvent(event, contract, file) {
  if (event.type !== "event") fail(`${file}: type must be event`);
  if (!contract.events[event.event]) fail(`${file}: unregistered event ${event.event}`);
  if (typeof event.subscriptionId !== "string") fail(`${file}: subscriptionId must be a string`);
  if (!Number.isInteger(event.seq) || event.seq < 1) fail(`${file}: seq must be positive integer`);
  validate(event.data, contract.definitions.HostSnapshot, contract, `${file}.data`);
}

async function walk(dir) {
  const entries = await readdir(dir, { withFileTypes: true });
  const files = [];
  for (const entry of entries) {
    const full = path.join(dir, entry.name);
    if (entry.isDirectory()) files.push(...(await walk(full)));
    else if (entry.name.endsWith(".cs")) files.push(full);
  }
  return files;
}

async function verifySource(contract) {
  const routerPath = path.join(srcRoot, "Bridge", "BridgeRouter.cs");
  const router = await readFile(routerPath, "utf8");
  const cases = [...router.matchAll(/case\s+"([^"]+)":/g)].map((match) => match[1]);
  const commandNames = Object.keys(contract.commands);
  for (const command of commandNames) {
    if (!cases.includes(command)) fail(`contract command not found in BridgeRouter: ${command}`);
  }
  for (const command of cases) {
    if (!contract.commands[command]) fail(`BridgeRouter command missing from contract: ${command}`);
  }

  const capabilityTablePath = path.join(srcRoot, "Bridge", "CapabilityTable.cs");
  const capabilityTable = await readFile(capabilityTablePath, "utf8");
  const allCommandsBlock = capabilityTable.match(/AllCommands\s*=\s*(?:new\[\]\s*)?\{([\s\S]*?)\};/);
  if (!allCommandsBlock) {
    fail("cannot read capability table AllCommands from CapabilityTable.cs");
  } else {
    const capabilities = [...allCommandsBlock[1].matchAll(/"([^"]+)"/g)].map((match) => match[1]);
    if (JSON.stringify(capabilities) !== JSON.stringify(contract.capabilities)) {
      fail("CapabilityTable AllCommands differ from contract capabilities");
    }
    if (!router.includes("_capabilities.Commands()")) {
      fail("bridge.hello does not use the capability table");
    }
    if (!router.includes("UNSUPPORTED_CAPABILITY")) {
      fail("BridgeRouter does not return UNSUPPORTED_CAPABILITY");
    }
    if (!router.includes("RequireCapability(request.Command)")) {
      fail("BridgeRouter does not gate commands through RequireCapability");
    }
  }

  const csFiles = await walk(srcRoot);
  const codes = new Set();
  for (const file of csFiles) {
    const text = await readFile(file, "utf8");
    for (const match of text.matchAll(/HostException\(\s*"([A-Z_]+)"/g)) codes.add(match[1]);
  }
  codes.add("PARTIAL_COMMIT");
  for (const code of codes) {
    if (!contract.errors.includes(code)) fail(`C# error code missing from contract: ${code}`);
  }
}

async function main() {
  const contract = await loadJson(contractPath);
  await verifySource(contract);

  const fixturesDir = path.join(root, "contracts", "fixtures");
  const manifest = await loadJson(path.join(fixturesDir, "manifest.json"));
  const fixtures = (await readdir(fixturesDir)).filter((name) => name.endsWith(".json") && name !== "manifest.json");
  for (const name of fixtures) {
    const file = path.join("contracts", "fixtures", name);
    const meta = manifest[name];
    if (!meta) {
      fail(`${file}: missing manifest entry`);
      continue;
    }
    const data = await loadJson(file);
    if (meta.kind === "request") {
      validateRequest(data, contract, file);
      if (data.command !== meta.command) fail(`${file}: command ${data.command} != manifest ${meta.command}`);
    } else if (meta.kind === "response") {
      validateResponse(data, contract, file, meta.command);
    } else if (meta.kind === "event") {
      validateEvent(data, contract, file);
    } else {
      fail(`${file}: unknown manifest kind ${meta.kind}`);
    }
  }
  for (const name of Object.keys(manifest)) {
    if (!fixtures.includes(name)) fail(`manifest fixture missing from disk: ${name}`);
  }

  if (failures.length > 0) {
    console.error(`Bridge contract validation FAILED (${failures.length})`);
    for (const message of failures) console.error(`- ${message}`);
    process.exit(1);
  }
  console.log(`Bridge contract HISTORICAL PASS: ${Object.keys(contract.commands).length} commands, ${fixtures.length} fixtures, ${contract.errors.length} error codes. (legacy snapshot only; active CDR: contracts/validate-cdr-cloud.mjs)`);
}

main().catch((error) => {
  console.error(error);
  process.exit(1);
});
