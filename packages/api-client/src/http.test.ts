import { describe, expect, it, vi } from 'vitest';
import { MockApi, SESSION_COOKIE, headersToRecord, installFetchMock } from './testing';
import { ApiError, request } from './http';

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
