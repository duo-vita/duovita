import { ContractState, catalogResponse, createSession, problem } from './contractFakes';
import { ChapterContractState, FIRST_HOME_CHAPTER_ID } from './chapterContract';

/**
 * Contract-faithful synthetic API used by Vitest (fetch stub) and Playwright (route mock).
 * Authorization mirrors the domain: only the two participants may read or mutate a world
 * (mallory is an outsider and receives 403), and only the admin role may read /api/admin/worlds.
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

function json(status: number, body: unknown): MockResponse {
  return { status, body, headers: { 'content-type': 'application/json' } };
}

function extractWorldId(path: string): string | null {
  const match = path.match(/^\/api\/worlds\/([^/]+)(?:\/|$)/);
  return match ? decodeURIComponent(match[1] ?? '') : null;
}

export class MockApi {
  readonly state = new ContractState();
  readonly chapter = new ChapterContractState();
  readonly calls: MockRequest[] = [];

  /** Test switches. */
  failLogin = false;
  /** Applies the chapter mutation, then returns a simulated unknown network result once. */
  unknownNextChapterResult = false;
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

  private forbidden(detail: string): MockResponse {
	return json(403, problem('Forbidden', detail, 403));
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
		headers: {
		  'set-cookie': `${SESSION_COOKIE}=${encodeURIComponent(body.userName)}; Path=/; HttpOnly; SameSite=Lax`
		}
	  };
	}

	if (method === 'POST' && path === '/api/auth/logout') {
	  this.lastLoginUser = null;
	  return { status: 204, headers: { 'set-cookie': `${SESSION_COOKIE}=; Path=/; Max-Age=0` } };
	}

	if (method === 'GET' && path === '/api/auth/me') {
	  if (!user) return json(401, problem('Unauthorized', 'Sign in first.', 401));
	  return json(200, createSession(user));
	}

	if (method === 'GET' && path === '/api/catalog') {
	  return json(200, catalogResponse());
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

	if (!user) return json(401, problem('Unauthorized', 'Sign in first.', 401));

	// Admin endpoint: role check only, never participant data.
	if (path === '/api/admin/worlds') {
	  if (method !== 'GET') return json(404, problem('Not Found', 'Admin endpoint is read-only.', 404));
	  if (user !== 'admin') return this.forbidden('Admin role required.');
	  return json(200, this.state.adminView());
	}

	// World routes: participants only (mallory is an outsider -> 403).
	if (path === '/api/worlds') {
		if (!this.state.isParticipant(this.state.world.worldId, user)) {
		return this.forbidden('Outsider: world access denied.');
		}
		if (method !== 'GET') return json(404, problem('Not Found', 'Worlds endpoint is read-only.', 404));
		return json(200, [this.state.world, this.chapter.worldView()]);
	}

	const invitationAccept = path.match(/^\/api\/pair-invitations\/([^/]+)\/accept$/);
	if (method === 'POST' && invitationAccept) {
		const body = (request.body ?? {}) as { token?: string; adultConfirmed?: boolean; privacyAcknowledged?: boolean; privacyVersion?: string; locale?: string };
		if (!body.token || !body.adultConfirmed || !body.privacyAcknowledged || body.privacyVersion !== 'privacy-v1') {
		return json(400, problem('Bad Request', 'The synthetic invitation consent is incomplete.', 400));
		}
		return json(200, {
		invitationId: decodeURIComponent(invitationAccept[1] ?? ''),
		chapterId: FIRST_HOME_CHAPTER_ID,
		status: 'accepted',
		acceptedAtUtc: '2026-01-01T09:00:00Z'
		});
	}

	if (path.startsWith('/api/chapters/')) {
		const chapterMatch = path.match(/^\/api\/chapters\/([^/]+)(?:\/(.*))?$/);
		const chapterId = decodeURIComponent(chapterMatch?.[1] ?? '');
		const operation = chapterMatch?.[2] ?? '';
		if (chapterId !== FIRST_HOME_CHAPTER_ID) return json(404, problem('Not Found', 'Chapter not found.', 404));
		if (!this.chapter.isParticipant(chapterId, user)) return this.forbidden('Chapter participant only.');
		if (method === 'GET' && operation.length === 0) {
		const view = this.chapter.view(user);
		return view ? json(200, view) : this.forbidden('The chapter is no longer available.');
		}

		const body = (request.body ?? {}) as Record<string, unknown>;
		const command = {
		actor: user,
		expectedVersion: Number(body.expectedVersion ?? 0),
		idempotencyKey: request.headers['idempotency-key'] ?? ''
		};
		let reply;
		if (method === 'PUT' && operation === 'wishes') {
		reply = this.chapter.submitWishes({
			...command,
			selectionIds: Array.isArray(body.selectionIds) ? body.selectionIds.map(String) : [],
			reserveBudget: body.reserveBudget === true,
			reasons: body.reasons && typeof body.reasons === 'object' ? body.reasons as Record<string, string> : {},
			draftVersion: Number(body.draftVersion ?? 0)
		});
		} else if (method === 'DELETE' && operation === 'wishes') reply = this.chapter.withdrawWishes(command);
		else if (method === 'POST' && operation === 'proposals') {
		reply = this.chapter.propose({ ...command, itemId: String(body.itemId ?? ''), quantity: Number(body.quantity ?? 0) });
		} else {
		const proposalDecision = operation.match(/^proposals\/([^/]+)\/(confirm|decline|withdraw|suggest-alternative)$/);
		if (method === 'POST' && proposalDecision) {
			reply = this.chapter.decision({
			...command,
			proposalId: decodeURIComponent(proposalDecision[1] ?? ''),
			kind: proposalDecision[2] as 'confirm' | 'decline' | 'withdraw' | 'suggest-alternative'
			});
		} else if (method === 'POST' && operation === 'finish/request') reply = this.chapter.requestFinish(command);
		else if (method === 'POST' && operation === 'finish/agree') reply = this.chapter.agreeFinish(command);
		else if (method === 'DELETE' && operation === 'finish') reply = this.chapter.withdrawFinish(command);
		else if (method === 'POST' && operation === 'exit') reply = this.chapter.exit(command);
		else return json(404, problem('Not Found', `No mock for ${method} ${path}.`, 404));
		}
		if (this.unknownNextChapterResult) {
		this.unknownNextChapterResult = false;
		return json(503, problem('Service Unavailable', 'The result is unknown; refetch the authoritative chapter state.', 503));
		}
		return json(reply.status, reply.body);
	}

	const worldId = extractWorldId(path);
	if (worldId !== null) {
	  if (worldId !== this.state.world.worldId) {
		return json(404, problem('Not Found', 'World not found.', 404));
	  }
	  if (!this.state.isParticipant(worldId, user)) {
		return this.forbidden('Outsider: world access denied.');
	  }

	  if (method === 'GET' && path === `/api/worlds/${worldId}`) {
		return json(200, this.state.world);
	  }

	  if (path === `/api/worlds/${worldId}/purchases`) {
		if (method === 'GET') return json(200, this.state.purchases);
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

	  const confirmMatch = path.match(/^\/api\/worlds\/[^/]+\/purchases\/([^/]+)\/confirm$/);
	  if (method === 'POST' && confirmMatch) {
		const reply = this.state.confirm({
		  worldId,
		  purchaseId: decodeURIComponent(confirmMatch[1] ?? ''),
		  confirmedBy: user,
		  idempotencyKey: request.headers['idempotency-key'] ?? ''
		});
		return json(reply.status, reply.body);
	  }
	}

	return json(404, problem('Not Found', `No mock for ${method} ${path}.`, 404));
  }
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
