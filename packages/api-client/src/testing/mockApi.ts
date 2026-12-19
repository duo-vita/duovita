import { ContractState, catalogResponse, createSession, problem } from './contractFakes';

/**
 * Contract-faithful synthetic API used by Vitest (fetch stub) and Playwright (route mock).
 * It follows contracts/openapi.json: cookie session, RFC 7807 errors, idempotent purchases.
 * Synthetic only — never used against real data or a real backend.
 */

export interface MockRequest {
  method: string;
  url: string;
  headers: Record<string, string>;
  body?: unknown;
}

export interface MockResponse {
  status: number;
  body?: unknown;
  headers?: Record<string, string>;
}

export const SESSION_COOKIE = 'duovita.auth';

export class MockApi {
  readonly state = new ContractState();
  readonly calls: MockRequest[] = [];
  /** Test switches. */
  failLogin = false;
  /** Vitest has no cookie jar; Playwright contexts do and should rely on real cookies. */
  cookieFallbackEnabled = true;
  private lastLoginUser: string | null = null;

  /** Simulates an existing cookie session for tests that do not exercise login. */
  loginAs(userName: string): void {
    this.lastLoginUser = userName;
  }

  private userFromCookie(cookie: string | undefined): string | null {
    if (!cookie) return null;
    for (const part of cookie.split(';')) {
      const [name, ...rest] = part.trim().split('=');
      if (name === SESSION_COOKIE) return decodeURIComponent(rest.join('='));
    }
    return null;
  }

  async handle(request: MockRequest): Promise<MockResponse> {
    this.calls.push(request);
    const url = new URL(request.url, 'http://duovita.test');
    const path = url.pathname;
    const method = request.method.toUpperCase();
    const user =
      this.userFromCookie(request.headers['cookie']) ??
      (this.cookieFallbackEnabled ? this.lastLoginUser : null);

    if (method === 'POST' && path === '/api/auth/login') {
      if (this.failLogin) return json(401, problem('Unauthorized', 'Unknown synthetic user.', 401));
      const body = (request.body ?? {}) as { userName?: string };
      if (!body.userName) return json(400, problem('Bad Request', 'userName is required.', 400));
      this.lastLoginUser = body.userName;
      return {
        status: 204,
        headers: { 'set-cookie': `${SESSION_COOKIE}=${encodeURIComponent(body.userName)}; Path=/; HttpOnly; SameSite=Lax` }
      };
    }

    if (method === 'POST' && path === '/api/auth/logout') {
      return { status: 204, headers: { 'set-cookie': `${SESSION_COOKIE}=; Path=/; Max-Age=0` } };
    }

    if (method === 'GET' && path === '/api/auth/me') {
      if (!user) return json(401, problem('Unauthorized', 'Sign in first.', 401));
      return json(200, createSession(user));
    }

    if (method === 'GET' && path === '/api/catalog') {
      return json(200, catalogResponse());
    }

    if (!user) return json(401, problem('Unauthorized', 'Sign in first.', 401));

    if (user === 'mallory' && (path.startsWith('/api/worlds') || path.startsWith('/api/admin'))) {
      return json(403, problem('Forbidden', 'Outsider: world access denied.', 403));
    }

    if (method === 'GET' && path === '/api/worlds') {
      return json(200, [this.state.world]);
    }

    if (method === 'GET' && path === '/api/admin/worlds') {
      if (user !== 'admin') return json(403, problem('Forbidden', 'Admin role required.', 403));
      return json(200, this.state.adminView());
    }

    const worldMatch = path.match(/^\/api\/worlds\/([^/]+)$/);
    if (method === 'GET' && worldMatch) {
      const worldId = decodeURIComponent(worldMatch[1] ?? '');
      if (worldId !== this.state.world.worldId) return json(404, problem('Not Found', 'World not found.', 404));
      return json(200, this.state.world);
    }

    const purchasesMatch = path.match(/^\/api\/worlds\/([^/]+)\/purchases$/);
    if (purchasesMatch) {
      const worldId = decodeURIComponent(purchasesMatch[1] ?? '');
      if (method === 'GET') {
        if (worldId !== this.state.world.worldId) return json(404, problem('Not Found', 'World not found.', 404));
        return json(200, this.state.purchases);
      }
      if (method === 'POST') {
        const body = (request.body ?? {}) as { itemId?: string; quantity?: number; note?: string };
        const reply = this.state.propose({
          worldId,
          itemId: body.itemId ?? '',
          quantity: body.quantity ?? 0,
          note: body.note ?? null,
          proposedBy: user,
          idempotencyKey: request.headers['idempotency-key'] ?? ''
        });
        return json(reply.status, reply.body);
      }
    }

    const confirmMatch = path.match(/^\/api\/worlds\/([^/]+)\/purchases\/([^/]+)\/confirm$/);
    if (method === 'POST' && confirmMatch) {
      const reply = this.state.confirm({
        worldId: decodeURIComponent(confirmMatch[1] ?? ''),
        purchaseId: decodeURIComponent(confirmMatch[2] ?? ''),
        confirmedBy: user,
        idempotencyKey: request.headers['idempotency-key'] ?? ''
      });
      return json(reply.status, reply.body);
    }

    if (method === 'GET' && path.startsWith('/api/health')) {
      return json(200, {
        status: 'ok',
        stage: 'synthetic',
        database: 'ok',
        orleans: 'ok',
        version: 'mock'
      });
    }

    return json(404, problem('Not Found', `No mock for ${method} ${path}.`, 404));
  }
}

function json(status: number, body: unknown): MockResponse {
  return { status, body, headers: { 'content-type': 'application/json' } };
}

/** Normalizes Headers/HeadersInit into a plain lowercase-key record. */
export function headersToRecord(headers: HeadersInit | undefined): Record<string, string> {
  const record: Record<string, string> = {};
  if (!headers) return record;
  const entries =
    headers instanceof Headers
      ? headers.entries()
      : Array.isArray(headers)
        ? headers
        : Object.entries(headers as Record<string, string>);
  for (const [key, value] of entries) {
    record[key.toLowerCase()] = Array.isArray(value) ? value.join(', ') : String(value);
  }
  return record;
}

/** Vitest adapter: replaces global fetch with the mock and records calls. */
export function installFetchMock(): { mock: MockApi; uninstall: () => void } {
  const mock = new MockApi();
  const original = globalThis.fetch;
  globalThis.fetch = async (input: RequestInfo | URL, init?: RequestInit) => {
    const url = typeof input === 'string' ? input : input instanceof URL ? input.toString() : input.url;
    const response = await mock.handle({
      method: init?.method ?? 'GET',
      url,
      headers: headersToRecord(init?.headers),
      body: typeof init?.body === 'string' ? JSON.parse(init.body) : undefined
    });
    return new Response(response.body === undefined ? null : JSON.stringify(response.body), {
      status: response.status,
      headers: response.headers
    });
  };
  return { mock, uninstall: () => void (globalThis.fetch = original) };
}
