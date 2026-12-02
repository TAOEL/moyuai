"use client";

import { useSyncExternalStore } from "react";
import { sessionSnapshot, subscribeSession, type SessionState } from "./web-session";

/** 组件订阅会话状态；服务端快照与客户端初值一致（loading），避免 hydration 不一致。 */
export function useWebSession(): SessionState {
  return useSyncExternalStore(subscribeSession, sessionSnapshot, sessionSnapshot);
}