import { describe, expect, it, vi } from 'vitest';
import { MockApi, SESSION_COOKIE, headersToRecord, installFetchMock } from './testing';
import { ApiError, request, resetApiBaseUrl, setApiBaseUrl, toAbsoluteUrl } from './http';

describe('api base url', () => {
  it('keeps relative paths on the web by default', () => {
    expect(toAbsoluteUrl('/api/worlds')).toBe('/api/worlds');
    expect(toAbsoluteUrl('/hubs/worlds')).toBe('/hubs/worlds');
  });

  it('uses the absolute base for native builds', () => {
    setApiBaseUrl('https://api.duovita.example/');
    expect(toAbsoluteUrl('/api/worlds')).toBe('https://api.duovita.example/api/worlds');
    expect(toAbsoluteUrl('/hubs/worlds')).toBe('https://api.duovita.example/hubs/worlds');
    resetApiBaseUrl();
  });

  it('passes absolute urls through unchanged', () => {
    setApiBaseUrl('https://api.duovita.example');
    expect(toAbsoluteUrl('https://other.example/x')).toBe('https://other.example/x');
    resetApiBaseUrl();
  });

  it('normalizes trailing slashes in the configured base', () => {
    setApiBaseUrl('  https://api.duovita.example///  ');
    expect(toAbsoluteUrl('/api/worlds')).toBe('https://api.duovita.example/api/worlds');
    resetApiBaseUrl();
  });
});

describe('http mutator', () => {
  it('returns the Orval envelope and sends credentials', async () => {
    const fetchMock = vi.fn(async () => new Response(JSON.stringify({ hello: 'world' }), { status: 200 }));
    vi.stubGlobal('fetch', fetchMock);

    const response = await request<{ data: { hello: string }; status: number }>('https://duovita.test/api/x');

    expect(response.data).toEqual({ hello: 'world' });
    expect(response.status).toBe(200);
    expect(fetchMock).toHaveBeenCalledWith(
      'https://duovita.test/api/x',
      expect.objectContaining({ credentials: 'include' })
    );
    vi.unstubAllGlobals();
  });

  it('returns an empty payload for 204', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response(null, { status: 204 })));
    const response = await request<{ data: undefined; status: number }>('https://duovita.test/api/auth/login', {
      method: 'POST'
    });
    expect(response.status).toBe(204);
    expect(response.data).toBeUndefined();
    vi.unstubAllGlobals();
  });

  it('throws ApiError with RFC 7807 details', async () => {
    const problem = { title: 'Forbidden', status: 403, detail: 'Outsider.', traceId: 't-1', errors: null };
    vi.stubGlobal('fetch', vi.fn(async () => new Response(JSON.stringify(problem), { status: 403 })));

    await expect(request('https://duovita.test/api/worlds/demo-world-1')).rejects.toMatchObject({
      name: 'ApiError',
      status: 403,
      problem
    });
    vi.unstubAllGlobals();
  });

  it('falls back to a textual problem when the body is not JSON', async () => {
    vi.stubGlobal('fetch', vi.fn(async () => new Response('gateway exploded', { status: 502 })));
    const error = await request('https://duovita.test/api/x').catch((reason: unknown) => reason);
    expect(error).toBeInstanceOf(ApiError);
    expect((error as ApiError).problem?.detail).toBe('gateway exploded');
    vi.unstubAllGlobals();
  });
});

describe('mock API', () => {
  it('issues a session cookie and serves the synthetic world', async () => {
    const api = new MockApi();
    const login = await api.handle({
      method: 'POST',
      url: 'https://duovita.test/api/auth/login',
      headers: { 'content-type': 'application/json' },
      body: { userName: 'alice' }
    });
    expect(login.status).toBe(204);
    expect(login.headers?.['set-cookie']).toContain(SESSION_COOKIE);

    const world = await api.handle({
      method: 'GET',
      url: 'https://duovita.test/api/worlds',
      headers: { cookie: `${SESSION_COOKIE}=alice` }
    });
    expect(world.status).toBe(200);
    expect((world.body as Array<{ worldId: string }>)[0]?.worldId).toBe('demo-world-1');
  });

  it('denies the outsider with 403', async () => {
    const api = new MockApi();
    const response = await api.handle({
      method: 'GET',
      url: 'https://duovita.test/api/worlds/demo-world-1',
      headers: { cookie: `${SESSION_COOKIE}=mallory` }
    });
    expect(response.status).toBe(403);
  });

  it('bumps the world version on propose without debiting', async () => {
    const api = new MockApi();
    api.loginAs('alice');
    const before = api.state.world.version;
    const response = await api.handle({
      method: 'POST',
      url: 'https://duovita.test/api/worlds/demo-world-1/purchases',
      headers: { 'idempotency-key': 'propose-key-0001' },
      body: { itemId: 'flowers', quantity: 1 }
    });
    expect(response.status).toBe(201);
    expect(api.state.world.version).toBe(before + 1);
    expect(api.state.world.budget).toBe(1000);
  });

  it('returns 409 when the proposer confirms their own purchase', async () => {
    const api = new MockApi();
    api.loginAs('alice');
    await api.handle({
      method: 'POST',
      url: 'https://duovita.test/api/worlds/demo-world-1/purchases',
      headers: { 'idempotency-key': 'propose-key-0002' },
      body: { itemId: 'flowers', quantity: 1 }
    });
    const response = await api.handle({
      method: 'POST',
      url: `https://duovita.test/api/worlds/demo-world-1/purchases/${api.state.purchases[0]?.purchaseId}/confirm`,
      headers: { 'idempotency-key': 'self-confirm-1' }
    });
    expect(response.status).toBe(409);
  });

  it('returns 409 for a new-key confirm of an already confirmed purchase', async () => {
    const api = new MockApi();
    api.loginAs('alice');
    await api.handle({
      method: 'POST',
      url: 'https://duovita.test/api/worlds/demo-world-1/purchases',
      headers: { 'idempotency-key': 'propose-key-0003' },
      body: { itemId: 'flowers', quantity: 1 }
    });
    api.loginAs('bob');
    const purchaseId = api.state.purchases[0]?.purchaseId ?? '';
    const first = await api.handle({
      method: 'POST',
      url: `https://duovita.test/api/worlds/demo-world-1/purchases/${purchaseId}/confirm`,
      headers: { 'idempotency-key': 'confirm-key-0001' }
    });
    expect(first.status).toBe(200);
    const second = await api.handle({
      method: 'POST',
      url: `https://duovita.test/api/worlds/demo-world-1/purchases/${purchaseId}/confirm`,
      headers: { 'idempotency-key': 'confirm-key-0002' }
    });
    expect(second.status).toBe(409);
    expect(api.state.world.budget).toBe(880);
  });

  it('accepts an over-budget proposal but rejects its confirmation with 409 (budget guards the debit)', async () => {
    const api = new MockApi();
    api.loginAs('alice');
    const proposed = await api.handle({
      method: 'POST',
      url: 'https://duovita.test/api/worlds/demo-world-1/purchases',
      headers: { 'idempotency-key': 'propose-key-0004' },
      body: { itemId: 'flowers', quantity: 10 }
    });
    expect(proposed.status).toBe(201);
    expect(api.state.world.budget).toBe(1000);

    api.loginAs('bob');
    const purchaseId = api.state.purchases[0]?.purchaseId ?? '';
    const confirmed = await api.handle({
      method: 'POST',
      url: `https://duovita.test/api/worlds/demo-world-1/purchases/${purchaseId}/confirm`,
      headers: { 'idempotency-key': 'confirm-key-0003' }
    });
    expect(confirmed.status).toBe(409);
    expect(api.state.world.budget).toBe(1000);
    expect(api.state.world.inventory).toEqual([]);
  });

  it('returns 403 when the outsider reads purchases', async () => {
    const api = new MockApi();
    api.loginAs('mallory');
    const response = await api.handle({
      method: 'GET',
      url: 'https://duovita.test/api/worlds/demo-world-1/purchases',
      headers: {}
    });
    expect(response.status).toBe(403);
  });

  it('normalizes Headers instances into lowercase records', () => {
    const headers = new Headers({ 'Idempotency-Key': 'abc12345' });
    expect(headersToRecord(headers)).toEqual({ 'idempotency-key': 'abc12345' });
  });

  it('installs a working fetch stub and uninstalls it', async () => {
    const original = globalThis.fetch;
    const { uninstall } = installFetchMock();
    const response = await fetch('https://duovita.test/api/catalog');
    expect(response.status).toBe(200);
    uninstall();
    expect(globalThis.fetch).toBe(original);
  });
});
