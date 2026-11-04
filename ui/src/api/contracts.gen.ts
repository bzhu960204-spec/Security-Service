// 临时手写，T0.9 起由 tools/Bulwark.ContractsGen 生成并覆盖，之后禁止手改。
// 内容来源：ADR-0002 §3 的 ServerInfo、ADR-0006 §3 的 RpcErrorCodes。

export interface ServerInfo {
  productVersion: string;
  apiVersion: number;
  environment: string;
  startedAtUtc: string;
  uptimeSeconds: number;
}

export const RpcErrorCodes = {
  AccessDenied: -32001,
  NotFound: -32002,
  InvalidArgument: -32003,
  FeatureDisabled: -32004,
  Conflict: -32005,
  RateLimited: -32006,
  VersionMismatch: -32007,
  ServiceUnavailable: -32010,
  ServerIdentityRejected: -32011,
  Timeout: -32012,
  MethodNotAllowed: -32013,
  InternalError: -32099,
} as const;
