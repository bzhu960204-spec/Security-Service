import { BridgeApiClient } from './bridgeClient';
import type { ApiClient } from './client';
import { MockApiClient } from './mockClient';

function createApiClient(): ApiClient {
  const webview = window.chrome?.webview;
  return webview ? new BridgeApiClient(webview) : new MockApiClient();
}

export const apiClient: ApiClient = createApiClient();
