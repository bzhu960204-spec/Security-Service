import { BridgeApiClient } from './bridgeClient';
import type { ApiClient } from './client';
import { MockApiClient, type MockScenario } from './mockClient';

function mockScenario(): MockScenario {
  return new URLSearchParams(window.location.search).get('mock') === 'empty' ? 'empty' : 'data';
}

function createApiClient(): ApiClient {
  const webview = window.chrome?.webview;
  return webview ? new BridgeApiClient(webview) : new MockApiClient(mockScenario());
}

export const apiClient: ApiClient = createApiClient();
