import { postApiWorldsWorldIdPurchases } from './generated/worlds/worlds';
import { postApiWorldsWorldIdPurchasesPurchaseIdConfirm } from './generated/worlds/worlds';
import type { ConfirmPurchaseRequest, ProposePurchaseRequest, PurchaseView } from './generated/model';

/**
 * Typed adapters for the two idempotent purchase endpoints.
 *
 * WHY: the approved contract declares `Idempotency-Key` as a required header on
 * `POST /api/worlds/{worldId}/purchases` and `POST /api/worlds/{worldId}/purchases/{purchaseId}/confirm`.
 * Orval 8.54 resolves the `$ref` parameter into `IdempotencyKeyParameter` but does not thread it
 * through the generated function signature (a generator limitation, not a contract change).
 * These adapters add the header explicitly and unwrap the response envelope.
 */

export const IDEMPOTENCY_KEY_HEADER = 'Idempotency-Key';

/** Contract constraint: 8–128 characters. */
export const IDEMPOTENCY_KEY_MIN_LENGTH = 8;
export const IDEMPOTENCY_KEY_MAX_LENGTH = 128;

export function isValidIdempotencyKey(key: string): boolean {
  return key.length >= IDEMPOTENCY_KEY_MIN_LENGTH && key.length <= IDEMPOTENCY_KEY_MAX_LENGTH;
}

export interface PurchaseCallOptions {
  signal?: AbortSignal;
}

export async function proposePurchase(
  worldId: string,
  body: ProposePurchaseRequest,
  idempotencyKey: string,
  options: PurchaseCallOptions = {}
): Promise<PurchaseView> {
  const response = await postApiWorldsWorldIdPurchases(worldId, body, {
    signal: options.signal,
    headers: { [IDEMPOTENCY_KEY_HEADER]: idempotencyKey }
  });
  return response.data as PurchaseView;
}

export async function confirmPurchase(
  worldId: string,
  purchaseId: string,
  idempotencyKey: string,
  body: ConfirmPurchaseRequest = {},
  options: PurchaseCallOptions = {}
): Promise<PurchaseView> {
  const response = await postApiWorldsWorldIdPurchasesPurchaseIdConfirm(worldId, purchaseId, body, {
    signal: options.signal,
    headers: { [IDEMPOTENCY_KEY_HEADER]: idempotencyKey }
  });
  return response.data as PurchaseView;
}
