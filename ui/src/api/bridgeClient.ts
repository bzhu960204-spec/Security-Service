import type { WebViewLike } from '../types/webview';
import type { ApiClient } from './client';
import { RpcErrorCodes, type SafetyStatus, type ServerInfo } from './contracts.gen';
import { ApiError } from './errors';
import type { ConnectionState, ShellInfo } from './shell';

const requestTimeoutMs = 30_000;

interface PendingRequest {
  resolve: (value: unknown) => void;
  reject: (reason: ApiError) => void;
  timer: ReturnType<typeof setTimeout>;
}

function isRecord(value: unknown): value is Record<string, unknown> {
  return typeof value === 'object' && value !== null;
}

function toApiError(error: unknown): ApiError {
  if (isRecord(error)) {
    const code = typeof error.code === 'number' ? error.code : RpcErrorCodes.InternalError;
    const message = typeof error.message === 'string' ? error.message : '未知错误';
    const correlationId = typeof error.correlationId === 'string' ? error.correlationId : null;
    return new ApiError(code, message, correlationId);
  }
  return new ApiError(RpcErrorCodes.InternalError, '未知错误', null);
}

/** ADR-0008 §3 的桥接协议：通过 WebView2 的 postMessage 与 Desktop 通信。 */
export class BridgeApiClient implements ApiClient {
  private readonly webview: WebViewLike;
  private readonly timeoutMs: number;
  private readonly pending = new Map<string, PendingRequest>();
  private readonly connectionListeners = new Set<(state: ConnectionState) => void>();

  constructor(webview: WebViewLike, timeoutMs: number = requestTimeoutMs) {
    this.webview = webview;
    this.timeoutMs = timeoutMs;
    this.webview.addEventListener('message', this.handleMessage);
  }

  getShellInfo(): Promise<ShellInfo> {
    return this.request<ShellInfo>('shell.getInfo');
  }

  getServerInfo(): Promise<ServerInfo> {
    return this.request<ServerInfo>('user.getServerInfo');
  }

  getSafetyStatus(): Promise<SafetyStatus> {
    return this.request<SafetyStatus>('user.getSafetyStatus');
  }

  onConnectionChanged(listener: (state: ConnectionState) => void): () => void {
    this.connectionListeners.add(listener);
    return () => {
      this.connectionListeners.delete(listener);
    };
  }

  dispose(): void {
    this.webview.removeEventListener('message', this.handleMessage);
    for (const request of this.pending.values()) {
      clearTimeout(request.timer);
    }
    this.pending.clear();
    this.connectionListeners.clear();
  }

  private request<T>(method: string, params: unknown = {}): Promise<T> {
    const id = crypto.randomUUID();
    return new Promise<T>((resolve, reject) => {
      const timer = setTimeout(() => {
        this.pending.delete(id);
        reject(new ApiError(RpcErrorCodes.Timeout, '请求超时', null));
      }, this.timeoutMs);
      this.pending.set(id, { resolve: (value) => resolve(value as T), reject, timer });
      this.webview.postMessage({ type: 'request', id, method, params });
    });
  }

  private readonly handleMessage = (event: MessageEvent<unknown>): void => {
    const message = event.data;
    if (!isRecord(message)) {
      return;
    }

    if (message.type === 'response' && typeof message.id === 'string') {
      const request = this.pending.get(message.id);
      if (!request) {
        return;
      }
      this.pending.delete(message.id);
      clearTimeout(request.timer);
      if (message.error !== undefined && message.error !== null) {
        request.reject(toApiError(message.error));
      } else {
        request.resolve(message.result);
      }
      return;
    }

    if (message.type === 'event' && message.name === 'connection.changed') {
      const payload = message.payload;
      if (isRecord(payload) && typeof payload.connected === 'boolean') {
        const state: ConnectionState = {
          connected: payload.connected,
          reason: typeof payload.reason === 'string' ? payload.reason : null,
        };
        for (const listener of [...this.connectionListeners]) {
          listener(state);
        }
      }
    }
  };
}
