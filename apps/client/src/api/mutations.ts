import { useRef } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import {
  confirmPurchase,
  deleteApiChaptersChapterIdFinish,
  deleteApiChaptersChapterIdWishes,
  postApiAuthLogin,
  postApiAuthLogout,
  postApiChaptersChapterIdExit,
  postApiChaptersChapterIdFinishAgree,
  postApiChaptersChapterIdFinishRequest,
  postApiChaptersChapterIdProposals,
  postApiChaptersChapterIdProposalsProposalIdConfirm,
  postApiChaptersChapterIdProposalsProposalIdDecline,
  postApiChaptersChapterIdProposalsProposalIdSuggestAlternative,
  postApiChaptersChapterIdProposalsProposalIdWithdraw,
  postApiPairInvitationsInvitationIdAccept,
  proposePurchase,
  putApiChaptersChapterIdWishes,
  unwrapData
} from '@duovita/api-client';
import type {
  ChapterMutationView,
  ChapterVersionRequest,
  PairInvitationAcceptRequest,
  PairInvitationAcceptView,
  ProposeChapterPurchaseRequest,
  ProposePurchaseRequest,
  PurchaseView,
  SubmitChapterWishesRequest,
  SubmitChapterWishesRequestReasons
} from '@duovita/api-client';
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

function useIdempotentChapterMutation<TVariables>(
  chapterId: string,
  operation: string,
  send: (variables: TVariables, idempotencyKey: string) => Promise<{ data: unknown }>
) {
  const queryClient = useQueryClient();
  const keys = useRef(new Map<string, string>());

  return useMutation({
    mutationKey: ['chapters', chapterId, operation] as const,
    mutationFn: async (variables: TVariables) => {
      const fingerprint = `${operation}:${JSON.stringify(variables)}`;
      let idempotencyKey = keys.current.get(fingerprint);
      if (!idempotencyKey) {
        idempotencyKey = createIdempotencyKey();
        keys.current.set(fingerprint, idempotencyKey);
      }
      return unwrapData<ChapterMutationView>(await send(variables, idempotencyKey));
    },
    onSettled: () => queryClient.refetchQueries({ queryKey: queryKeys.chapter(chapterId) })
  });
}

export interface SubmitChapterWishesInput {
  selectionIds: string[];
  reserveBudget: boolean;
  reasons?: Record<string, string>;
  expectedVersion: number;
  draftVersion: number;
}

export function useSubmitChapterWishes(chapterId: string) {
  return useIdempotentChapterMutation<SubmitChapterWishesInput>(
    chapterId,
    'submit-wishes',
    (input, idempotencyKey) =>
      putApiChaptersChapterIdWishes(
        chapterId,
        {
          ...input,
          reasons: input.reasons as SubmitChapterWishesRequestReasons | undefined
        } satisfies SubmitChapterWishesRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

export interface ChapterVersionInput {
  expectedVersion: number;
}

export function useWithdrawChapterWishes(chapterId: string) {
  return useIdempotentChapterMutation<ChapterVersionInput>(
    chapterId,
    'withdraw-wishes',
    (input, idempotencyKey) =>
      deleteApiChaptersChapterIdWishes(
        chapterId,
        input satisfies ChapterVersionRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

export interface ProposeChapterPurchaseInput {
  itemId: string;
  expectedVersion: number;
}

export function useProposeChapterPurchase(chapterId: string) {
  return useIdempotentChapterMutation<ProposeChapterPurchaseInput>(
    chapterId,
    'propose',
    (input, idempotencyKey) =>
      postApiChaptersChapterIdProposals(
        chapterId,
        { ...input, quantity: 1 } satisfies ProposeChapterPurchaseRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

export interface ChapterProposalDecisionInput extends ChapterVersionInput {
  proposalId: string;
}

export function useConfirmChapterProposal(chapterId: string) {
  return useIdempotentChapterMutation<ChapterProposalDecisionInput>(
    chapterId,
    'confirm-proposal',
    ({ proposalId, expectedVersion }, idempotencyKey) =>
      postApiChaptersChapterIdProposalsProposalIdConfirm(
        chapterId,
        proposalId,
        { expectedVersion } satisfies ChapterVersionRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

export function useDeclineChapterProposal(chapterId: string) {
  return useIdempotentChapterMutation<ChapterProposalDecisionInput>(
    chapterId,
    'decline-proposal',
    ({ proposalId, expectedVersion }, idempotencyKey) =>
      postApiChaptersChapterIdProposalsProposalIdDecline(
        chapterId,
        proposalId,
        { expectedVersion } satisfies ChapterVersionRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

export function useWithdrawChapterProposal(chapterId: string) {
  return useIdempotentChapterMutation<ChapterProposalDecisionInput>(
    chapterId,
    'withdraw-proposal',
    ({ proposalId, expectedVersion }, idempotencyKey) =>
      postApiChaptersChapterIdProposalsProposalIdWithdraw(
        chapterId,
        proposalId,
        { expectedVersion } satisfies ChapterVersionRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

export function useSuggestChapterAlternative(chapterId: string) {
  return useIdempotentChapterMutation<ChapterProposalDecisionInput>(
    chapterId,
    'suggest-alternative',
    ({ proposalId, expectedVersion }, idempotencyKey) =>
      postApiChaptersChapterIdProposalsProposalIdSuggestAlternative(
        chapterId,
        proposalId,
        { expectedVersion } satisfies ChapterVersionRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

export function useRequestChapterFinish(chapterId: string) {
  return useIdempotentChapterMutation<ChapterVersionInput>(
    chapterId,
    'request-finish',
    (input, idempotencyKey) =>
      postApiChaptersChapterIdFinishRequest(
        chapterId,
        input satisfies ChapterVersionRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

export function useAgreeChapterFinish(chapterId: string) {
  return useIdempotentChapterMutation<ChapterVersionInput>(
    chapterId,
    'agree-finish',
    (input, idempotencyKey) =>
      postApiChaptersChapterIdFinishAgree(
        chapterId,
        input satisfies ChapterVersionRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

export function useWithdrawChapterFinish(chapterId: string) {
  return useIdempotentChapterMutation<ChapterVersionInput>(
    chapterId,
    'withdraw-finish',
    (input, idempotencyKey) =>
      deleteApiChaptersChapterIdFinish(
        chapterId,
        input satisfies ChapterVersionRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

export function useExitChapter(chapterId: string) {
  return useIdempotentChapterMutation<ChapterVersionInput>(
    chapterId,
    'exit',
    (input, idempotencyKey) =>
      postApiChaptersChapterIdExit(
        chapterId,
        input satisfies ChapterVersionRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

export function useAcceptPairInvitation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: async ({ invitationId, request }: {
      invitationId: string;
      request: PairInvitationAcceptRequest;
    }) => unwrapData<PairInvitationAcceptView>(
      await postApiPairInvitationsInvitationIdAccept(invitationId, request)
    ),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: queryKeys.worlds })
  });
}
