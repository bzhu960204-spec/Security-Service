import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/errors';
import { RpcErrorCodes } from './contracts.gen';
import { BridgeApiClient } from './bridgeClient';
import type { WebViewLike } from '../types/webview';

type Listener = (event: MessageEvent<unknown>) => void;

class FakeWebView implements WebViewLike {
  readonly sent: Record<string, unknown>[] = [];
  private readonly listeners = new Set<Listener>();

  postMessage(message: unknown): void {
    this.sent.push(message as Record<string, unknown>);
  }

  addEventListener(_type: 'message', listener: Listener): void {
    this.listeners.add(listener);
  }

  removeEventListener(_type: 'message', listener: Listener): void {
    this.listeners.delete(listener);
  }

  get listenerCount(): number {
    return this.listeners.size;
  }

  receive(data: unknown): void {
    for (const listener of this.listeners) {
      listener({ data } as MessageEvent<unknown>);
    }
  }

  idOf(index: number): string {
    return this.sent[index]?.id as string;
  }
}

const serverInfo = (version: string) => ({
  productVersion: version,
  apiVersion: 1,
  environment: 'Test',
  startedAtUtc: '2026-11-04T00:00:00Z',
  uptimeSeconds: 1,
});

describe('BridgeApiClient', () => {
  let webview: FakeWebView;
  let client: BridgeApiClient;

  beforeEach(() => {
    webview = new FakeWebView();
    client = new BridgeApiClient(webview);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('sends the mapped method name and resolves the response with the matching id', async () => {
    const promise = client.getServerInfo();

    expect(webview.sent[0]).toMatchObject({ type: 'request', method: 'user.getServerInfo' });
    webview.receive({ type: 'response', id: webview.idOf(0), result: serverInfo('1.0') });

    await expect(promise).resolves.toMatchObject({ productVersion: '1.0' });
  });

  it('maps getShellInfo to shell.getInfo', () => {
    void client.getShellInfo();

    expect(webview.sent[0]).toMatchObject({ method: 'shell.getInfo' });
  });

  it('matches out-of-order responses to their own requests', async () => {
    const first = client.getServerInfo();
    const second = client.getShellInfo();

    webview.receive({
      type: 'response',
      id: webview.idOf(1),
      result: { desktopVersion: 'd', environment: 'Test', connected: true },
    });
    webview.receive({ type: 'response', id: webview.idOf(0), result: serverInfo('first') });

    await expect(second).resolves.toMatchObject({ desktopVersion: 'd' });
    await expect(first).resolves.toMatchObject({ productVersion: 'first' });
  });

  it('rejects with ApiError when the response carries an error', async () => {
    const promise = client.getServerInfo();

    webview.receive({
      type: 'response',
      id: webview.idOf(0),
      error: {
        code: RpcErrorCodes.ServiceUnavailable,
        message: '无法连接壁垒服务',
        correlationId: 'c-1',
      },
    });

    const error = await promise.catch((e: unknown) => e);
    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({
      code: RpcErrorCodes.ServiceUnavailable,
      message: '无法连接壁垒服务',
      correlationId: 'c-1',
    });
  });

  it('rejects with a Timeout ApiError after 30 seconds and ignores a late response', async () => {
    vi.useFakeTimers();
    const promise = client.getServerInfo();
    const assertion = expect(promise).rejects.toMatchObject({
      code: RpcErrorCodes.Timeout,
      message: '请求超时',
    });

    await vi.advanceTimersByTimeAsync(30_000);
    await assertion;

    expect(() =>
      webview.receive({ type: 'response', id: webview.idOf(0), result: serverInfo('late') }),
    ).not.toThrow();
  });

  it('ignores responses with an unknown id', async () => {
    const promise = client.getServerInfo();

    webview.receive({ type: 'response', id: 'unknown', result: serverInfo('wrong') });
    webview.receive({ type: 'response', id: webview.idOf(0), result: serverInfo('right') });

    await expect(promise).resolves.toMatchObject({ productVersion: 'right' });
  });

  it('notifies listeners of connection.changed until they unsubscribe', () => {
    const listener = vi.fn();
    const unsubscribe = client.onConnectionChanged(listener);

    webview.receive({ type: 'event', name: 'connection.changed', payload: { connected: false } });
    unsubscribe();
    webview.receive({ type: 'event', name: 'connection.changed', payload: { connected: true } });

    expect(listener).toHaveBeenCalledTimes(1);
    expect(listener).toHaveBeenCalledWith({ connected: false, reason: null });
  });

  it('passes the disconnect reason of connection.changed to listeners', () => {
    const listener = vi.fn();
    client.onConnectionChanged(listener);

    webview.receive({
      type: 'event',
      name: 'connection.changed',
      payload: { connected: false, reason: '版本不一致' },
    });

    expect(listener).toHaveBeenCalledWith({ connected: false, reason: '版本不一致' });
  });

  it('ignores connection.changed events whose payload is malformed', () => {
    const listener = vi.fn();
    client.onConnectionChanged(listener);

    webview.receive({ type: 'event', name: 'connection.changed', payload: { connected: 'yes' } });
    webview.receive({ type: 'event', name: 'connection.changed', payload: null });

    expect(listener).not.toHaveBeenCalled();
  });

  it('removes its message listener on dispose', () => {
    client.dispose();

    expect(webview.listenerCount).toBe(0);
  });

  it('sends params for methods that take a request', () => {
    void client.queryMutations({ beforeId: 42, limit: 50 });
    void client.getEventStats({ from: '2026-11-29T00:00:00Z' });

    expect(webview.sent[0]).toMatchObject({
      type: 'request',
      method: 'user.queryMutations',
      params: { beforeId: 42, limit: 50 },
    });
    expect(webview.sent[1]).toMatchObject({
      method: 'user.getEventStats',
      params: { from: '2026-11-29T00:00:00Z' },
    });
  });

  it('sends empty params for methods without a request', () => {
    void client.getFeatures();

    expect(webview.sent[0]).toMatchObject({ method: 'user.getFeatures', params: {} });
  });

  it('maps the activity methods to the whitelisted bridge methods', () => {
    const query = {
      from: '2026-11-30T00:00:00Z',
      to: null,
      imageContains: 'notepad',
      beforeId: 10,
      limit: 50,
    };
    void client.getSysmonStatus();
    void client.queryProcessActivity(query);
    void client.queryNetworkActivity(query);

    expect(webview.sent[0]).toMatchObject({ method: 'user.getSysmonStatus', params: {} });
    expect(webview.sent[1]).toMatchObject({ method: 'user.queryProcessActivity', params: query });
    expect(webview.sent[2]).toMatchObject({ method: 'user.queryNetworkActivity', params: query });
  });

  it('maps the compliance methods and resolves a never-run report as null', async () => {
    const report = client.getComplianceReport();
    void client.runComplianceCheck();

    expect(webview.sent[0]).toMatchObject({ method: 'user.getComplianceReport', params: {} });
    expect(webview.sent[1]).toMatchObject({ method: 'user.runComplianceCheck', params: {} });
    webview.receive({ type: 'response', id: webview.idOf(0), result: null });

    await expect(report).resolves.toBeNull();
  });

  it('maps the Defender methods and sends only the scan kind', () => {
    void client.getDefenderStatus();
    void client.getDefenderThreats();
    void client.startDefenderScan({ kind: 'Full' });
    void client.updateDefenderSignatures();

    expect(webview.sent[0]).toMatchObject({ method: 'user.getDefenderStatus', params: {} });
    expect(webview.sent[1]).toMatchObject({ method: 'user.getDefenderThreats', params: {} });
    expect(webview.sent[2]).toEqual(
      expect.objectContaining({ method: 'user.startDefenderScan', params: { kind: 'Full' } }),
    );
    expect(webview.sent[3]).toMatchObject({ method: 'user.updateDefenderSignatures', params: {} });
  });

  it('sends runAdminCommand as shell.runAdminCommand without a timeout', async () => {
    vi.useFakeTimers();
    const request = {
      command: 'RevertMutation',
      feature: null,
      mode: null,
      checkId: null,
      mutationId: 7,
      changeId: null,
    } as const;
    const promise = client.runAdminCommand(request);

    expect(webview.sent[0]).toMatchObject({ method: 'shell.runAdminCommand', params: request });
    // 用户可能在 UAC 中停留很久：不能因为 30 秒超时而提前失败
    await vi.advanceTimersByTimeAsync(120_000);
    webview.receive({
      type: 'response',
      id: webview.idOf(0),
      result: { outcome: 'Succeeded', exitCode: 0 },
    });

    await expect(promise).resolves.toEqual({ outcome: 'Succeeded', exitCode: 0 });
  });

  it('notifies listeners of server.notification until they unsubscribe', () => {
    const listener = vi.fn();
    const unsubscribe = client.onServerNotification(listener);

    webview.receive({
      type: 'event',
      name: 'server.notification',
      payload: { topic: 'EventsAppended', maxSeverity: 'Warning' },
    });
    unsubscribe();
    webview.receive({
      type: 'event',
      name: 'server.notification',
      payload: { topic: 'SafetyChanged', maxSeverity: null },
    });

    expect(listener).toHaveBeenCalledTimes(1);
    expect(listener).toHaveBeenCalledWith({ topic: 'EventsAppended', maxSeverity: 'Warning' });
  });

  it('ignores server.notification events whose topic is unknown or malformed', () => {
    const listener = vi.fn();
    client.onServerNotification(listener);

    webview.receive({ type: 'event', name: 'server.notification', payload: { topic: 'Bogus' } });
    webview.receive({ type: 'event', name: 'server.notification', payload: { topic: 1 } });
    webview.receive({ type: 'event', name: 'server.notification', payload: null });

    expect(listener).not.toHaveBeenCalled();
  });

  it('maps preferences to shell.getPreferences and shell.setPreferences with only the known field', () => {
    void client.getPreferences();
    const extended = { notificationsEnabled: false, extra: 1 };
    void client.setPreferences(extended);

    expect(webview.sent[0]).toMatchObject({ method: 'shell.getPreferences', params: {} });
    expect(webview.sent[1]).toMatchObject({ method: 'shell.setPreferences' });
    expect(webview.sent[1]?.params).toEqual({ notificationsEnabled: false });
  });

  it('passes the path of shell.navigate to listeners until they unsubscribe', () => {
    const listener = vi.fn();
    const unsubscribe = client.onNavigate(listener);

    webview.receive({ type: 'event', name: 'shell.navigate', payload: { path: '/events' } });
    webview.receive({ type: 'event', name: 'shell.navigate', payload: { path: 1 } });
    webview.receive({ type: 'event', name: 'shell.navigate', payload: null });
    unsubscribe();
    webview.receive({ type: 'event', name: 'shell.navigate', payload: { path: '/settings' } });

    expect(listener).toHaveBeenCalledTimes(1);
    expect(listener).toHaveBeenCalledWith('/events');
  });
});
