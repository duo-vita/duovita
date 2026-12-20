import { useMutation, useQueryClient } from '@tanstack/react-query';
import {
  confirmPurchase,
  postApiAuthLogin,
  postApiAuthLogout,
  proposePurchase
} from '@duovita/api-client';
import type { ProposePurchaseRequest, PurchaseView } from '@duovita/api-client';
import { createIdempotencyKey } from '../lib/idempotency';
import { queryKeys } from './queries';
import { clearSessionMarker } from '../lib/sessionMarker';

export function useLogin() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async (userName: string) => {
      await postApiAuthLogin({ userName });
      return queryClient.invalidateQueries({ queryKey: queryKeys.session });
    }
  });
}

export function useLogout() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async () => {
      await postApiAuthLogout();
    },
    onSettled: () => {
      // A deliberate sign-out is not an expired session: the login page must not claim one.
      clearSessionMarker();
      return queryClient.clear();
    }
  });
}

export interface ProposePurchaseInput {
  itemId: string;
  quantity: number;
  note?: string;
}

export function useProposePurchase(worldId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (input: ProposePurchaseInput): Promise<PurchaseView> =>
      proposePurchase(
        worldId,
        {
          itemId: input.itemId,
          quantity: input.quantity,
          note: input.note?.trim() ? input.note.trim() : null
        } satisfies ProposePurchaseRequest,
        createIdempotencyKey()
      ),
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: queryKeys.purchases(worldId) }),
        queryClient.invalidateQueries({ queryKey: queryKeys.world(worldId) })
      ])
  });
}

export function useConfirmPurchase(worldId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (purchaseId: string): Promise<PurchaseView> =>
      confirmPurchase(worldId, purchaseId, createIdempotencyKey()),
    onSuccess: () =>
      Promise.all([
        queryClient.invalidateQueries({ queryKey: queryKeys.purchases(worldId) }),
        queryClient.invalidateQueries({ queryKey: queryKeys.world(worldId) })
      ])
  });
}
