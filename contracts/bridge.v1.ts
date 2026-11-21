/**
 * DESIGN STUDIO Bridge protocol v1 (frozen for 0.1.0 behavior).
 *
 * Casing note:
 * - host.* results are PascalCase because the C# HostSnapshot / ShapeSnapshot
 *   objects are serialized directly.
 * - font.* / text.* / hello / events results are camelCase.
 * - Do not silently unify casing in v1. A v2 contract can normalize it with a
 *   compatibility layer.
 */

export type ProtocolVersion = "1";

export type BridgeCommand =
  | "bridge.hello"
  | "host.ping"
  | "host.getSnapshot"
  | "host.createRectangle"
  | "host.modifySelection"
  | "font.list"
  | "text.list"
  | "text.replaceFont"
  | "text.fitSize"
  | "text.setFillColor"
  | "events.subscribe"
  | "events.unsubscribe";

export type Capability =
  | "host.getSnapshot"
  | "host.createRectangle"
  | "host.modifySelection"
  | "events.subscribe"
  | "events.unsubscribe"
  | "font.list"
  | "text.list"
  | "text.replaceFont"
  | "text.fitSize"
  | "text.setFillColor";

export type Scope = "selection" | "page";

export interface EmptyPayload {
  [key: string]: never;
}

export interface HelloPayload {
  client?: string;
}

export interface CreateRectanglePayload {
  x: number;
  y: number;
  width: number;
  height: number;
}

export interface ModifySelectionPayload {
  width?: number;
  height?: number;
  deltaX?: number;
  deltaY?: number;
}

export interface FontListPayload {
  query?: string;
  limit?: number;
  includeStyles?: boolean;
}

export interface TextListPayload {
  scope?: Scope;
  includeGeometry?: boolean;
  includeTextPreview?: boolean;
  maxItems?: number;
}

export interface TextPadding {
  left?: number;
  right?: number;
  top?: number;
  bottom?: number;
}

export interface TextReplaceFontPayload {
  scope?: Scope;
  sourceFont?: string;
  targetFont: string;
  targetStyle?: string;
  includeArtistic?: boolean;
  includeParagraph?: boolean;
  expandGroups?: boolean;
  maxItems?: number;
}

export interface TextFitSizePayload {
  scope?: Scope;
  containerShapeId?: number;
  width?: number;
  height?: number;
  padding?: TextPadding;
  unit: "mm";
  minFontSize?: number;
  maxFontSize?: number;
  includeArtistic?: boolean;
  includeParagraph?: boolean;
  expandGroups?: boolean;
  maxItems?: number;
}

export interface TextSetFillColorPayload {
  scope?: Scope;
  /** #RRGGBB */
  color: string;
  includeArtistic?: boolean;
  includeParagraph?: boolean;
  expandGroups?: boolean;
  maxItems?: number;
}

export interface PayloadByCommand {
  "bridge.hello": HelloPayload;
  "host.ping": EmptyPayload;
  "host.getSnapshot": EmptyPayload;
  "host.createRectangle": CreateRectanglePayload;
  "host.modifySelection": ModifySelectionPayload;
  "font.list": FontListPayload;
  "text.list": TextListPayload;
  "text.replaceFont": TextReplaceFontPayload;
  "text.fitSize": TextFitSizePayload;
  "text.setFillColor": TextSetFillColorPayload;
  "events.subscribe": EmptyPayload;
  "events.unsubscribe": EmptyPayload;
}

export interface BridgeRequest<C extends BridgeCommand = BridgeCommand> {
  protocolVersion: ProtocolVersion;
  /** null for bridge.hello; current session id for every other command. */
  hostSessionId: string | null;
  requestId: string;
  command: C;
  payload: PayloadByCommand[C];
}

export interface BridgeError {
  code: BridgeErrorCode | (string & {});
  message: string;
}

export type BridgeErrorCode =
  | "INVALID_MESSAGE"
  | "PROTOCOL_MISMATCH"
  | "SESSION_MISMATCH"
  | "COMMAND_NOT_ALLOWED"
  | "INVALID_ARGUMENT"
  | "INVALID_COLOR"
  | "NO_DOCUMENT"
  | "NO_SELECTION"
  | "EMPTY_SELECTION"
  | "LIMIT_EXCEEDED"
  | "FONT_NOT_FOUND"
  | "FONT_ENUM_FAILED"
  | "TEXT_NOT_FOUND"
  | "PARTIAL_COMMIT"
  | "CDR_WRITE_FAILED"
  | "HOST_UNAVAILABLE"
  | "HOST_DISPOSED"
  | "HOST_BUSY"
  | "HOST_DISPATCH_FAILED"
  | "HOST_TIMEOUT"
  | "CONTAINER_NOT_FOUND"
  | "EVENT_SUBSCRIBE_FAILED"
  | "UNSUPPORTED_CAPABILITY";

export interface BridgeSuccess<T> {
  type: "response";
  requestId: string;
  ok: true;
  hostSessionId: string;
  data: T;
  error?: never;
}

export interface BridgeFailure {
  type: "response";
  requestId: string;
  ok: false;
  hostSessionId: string;
  data?: never;
  error: BridgeError;
}

export type BridgeResponse<T> = BridgeSuccess<T> | BridgeFailure;

export type HostName =
  | "CorelDRAW 2024"
  | "Adobe Photoshop 2026"
  | "Adobe Illustrator 2026";

export interface HelloResult {
  host: HostName;
  hostVersion: string;
  hostSessionId: string;
  protocolVersion: ProtocolVersion;
  capabilities: Capability[];
}

export interface PingResult {
  timestamp: string;
}

export interface ShapeSnapshot {
  StaticId: number;
  Name: string;
  Type: string;
  PositionX: number;
  PositionY: number;
  Width: number;
  Height: number;
}

export interface HostSnapshot {
  Host: string;
  HostVersion: string;
  ProcessId: number;
  HasDocument: boolean;
  DocumentName: string | null;
  FileName: string | null;
  PageCount: number;
  ActivePage: string | null;
  ActivePageIndex: number;
  ActiveLayer: string | null;
  DocumentUnit: string | null;
  SelectionCount: number;
  SelectedShape: ShapeSnapshot | null;
  ReadError: string | null;
}

export interface FontInfo {
  family: string;
  style: string;
  fullName: string;
  postScriptName: string;
  isInstalled: boolean;
}

export interface FontListResult {
  total: number;
  returned: number;
  truncated: boolean;
  items: FontInfo[];
}

export interface TextBounds {
  x: number;
  y: number;
  width: number;
  height: number;
}

export interface TextFillInfo {
  kind: string;
  hex: string | null;
}

export interface TextItemSnapshot {
  staticId: number;
  pageIndex: number;
  name: string;
  kind: string;
  fontFamily: string;
  fontStyle: string;
  fontSize: number | null;
  textPreview: string | null;
  charCount: number;
  fill: TextFillInfo | null;
  bounds: TextBounds | null;
  rotation: number;
  locked: boolean;
  skipReason: string | null;
}

export interface TextListResult {
  scope: Scope;
  documentUnit: string;
  pageIndex: number;
  total: number;
  returned: number;
  truncated: boolean;
  items: TextItemSnapshot[];
}

export interface TextMutationItem {
  staticId: number;
  status: string;
  reason?: string;
  fromFont?: string;
  toFont?: string;
  beforeFontSize?: number;
  afterFontSize?: number;
  beforeBounds?: TextBounds;
  afterBounds?: TextBounds;
  fits?: boolean;
}

export interface TextMutationResult {
  operationId: string;
  total: number;
  changed: number;
  skipped: number;
  failed: number;
  colorShift: boolean;
  items: TextMutationItem[];
}

export interface SubscribeResult {
  subscriptionId: string;
}

export interface UnsubscribeResult {
  unsubscribed: true;
}

export interface ResultByCommand {
  "bridge.hello": HelloResult;
  "host.ping": PingResult;
  "host.getSnapshot": HostSnapshot;
  "host.createRectangle": ShapeSnapshot;
  "host.modifySelection": ShapeSnapshot;
  "font.list": FontListResult;
  "text.list": TextListResult;
  "text.replaceFont": TextMutationResult;
  "text.fitSize": TextMutationResult;
  "text.setFillColor": TextMutationResult;
  "events.subscribe": SubscribeResult;
  "events.unsubscribe": UnsubscribeResult;
}

export type ResponseFor<C extends BridgeCommand> = BridgeResponse<ResultByCommand[C]>;

export type HostEventName = "host.documentClosed" | "host.selectionChanged";

export interface BridgeEvent {
  type: "event";
  event: HostEventName;
  hostSessionId: string;
  subscriptionId: string;
  seq: number;
  data: HostSnapshot;
}

export const CLIENT_LIMITS = {
  requestTimeoutMs: 35000,
  longRequestTimeoutMs: 65000,
  operationLockStaleMs: 120000,
  maxMessageBytes: 1024 * 1024,
} as const;
