import { useRef } from 'react';
import { useMutation, useQueryClient } from '@tanstack/react-query';
import {
  confirmPurchase,
  deleteApiChaptersChapterIdFinish,
  deleteApiChaptersChapterIdWishes,
  postApiAuthLogin,
  postApiAuthLogout,
  postApiChaptersChapterIdBlock,
  postApiChaptersChapterIdExit,
  postApiChaptersChapterIdFinishAgree,
  postApiChaptersChapterIdFinishRequest,
  postApiChaptersChapterIdMessages,
  postApiChaptersChapterIdProposals,
  postApiChaptersChapterIdProposalsProposalIdConfirm,
  postApiChaptersChapterIdProposalsProposalIdDecline,
  postApiChaptersChapterIdProposalsProposalIdSuggestAlternative,
  postApiChaptersChapterIdProposalsProposalIdWithdraw,
  postApiChaptersChapterIdReports,
  postApiPairInvitationsInvitationIdAccept,
  proposePurchase,
  putApiChaptersChapterIdWishes,
  putApiChaptersChapterIdFeedback,
  putApiRemindersSettings,
  unwrapData
} from '@duovita/api-client';
import type {
  ChapterFeedbackAckView,
  ChapterMessageView,
  ChapterMutationView,
  ChapterReportAckView,
  ChapterVersionRequest,
  FileChapterReportRequest,
  PairInvitationAcceptRequest,
  PairInvitationAcceptView,
  ProposeChapterPurchaseRequest,
  ProposePurchaseRequest,
  PurchaseView,
  ReminderSettingsView,
  SaveReminderSettingsRequest,
  SubmitChapterWishesRequest,
  SubmitChapterWishesRequestReasons
} from '@duovita/api-client';
import { createIdempotencyKey } from '../lib/idempotency';
import { type ChapterFeedbackChoice } from '../lib/chapterFeedback';
import { mergeChapterMessages, type ChapterMessagesCache } from '../lib/chapterMessages';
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

/**
 * Per-action idempotency key store (review M2/M5): every NEW user action gets a fresh key,
 * so re-choosing a previously submitted answer (or re-sending the same text) can never make
 * the server replay an older stored result. The key stays stable across retries of the SAME
 * action (same action while the previous attempt did not succeed) and is cleared on success,
 * so a deliberate repeat is a new action with a new key.
 */
function useActionIdempotencyKey<TAction>(isEqual: (a: TAction, b: TAction) => boolean) {
  const stored = useRef<{ action: TAction; key: string } | null>(null);

  return {
    keyFor(action: TAction): string {
      const current = stored.current;
      if (current && isEqual(current.action, action)) return current.key;
      const key = createIdempotencyKey();
      stored.current = { action, key };
      return key;
    },
    reset(): void {
      stored.current = null;
    }
  };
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

/**
 * Feature #52: sends one chapter message (FR-102, FR-107). Keys are generated per
 * compose-and-send ACTION (review M5): sending the identical text twice is two distinct
 * actions with two distinct keys, so both messages are stored. A retry of the same send
 * after a failed attempt reuses that attempt's key, so a network retry cannot duplicate a
 * message. The send merges the authoritative ChapterMessageView into the history cache
 * before a reconciling refetch.
 */
export function useSendChapterMessage(chapterId: string) {
  const queryClient = useQueryClient();
  const actions = useActionIdempotencyKey<string>((a, b) => a === b);

  return useMutation({
    mutationKey: ['chapters', chapterId, 'send-message'] as const,
    mutationFn: async (body: string): Promise<ChapterMessageView> =>
      unwrapData<ChapterMessageView>(
        await postApiChaptersChapterIdMessages(
          chapterId,
          { body },
          { headers: { 'Idempotency-Key': actions.keyFor(body) } }
        )
      ),
    onSuccess: (message) => {
      actions.reset();
      queryClient.setQueryData<ChapterMessagesCache>(
        queryKeys.chapterMessages(chapterId),
        (current) => mergeChapterMessages(current, [message], message.seq)
      );
      return queryClient.invalidateQueries({ queryKey: queryKeys.chapterMessages(chapterId) });
    }
  });
}

/**
 * Feature #52 block action (FR-105): terminal contact prevention for BOTH participants. After it
 * succeeds the authoritative chapter read returns 403 for both sides, which the chapter screen
 * renders as the neutral contact-prevented state.
 */
export function useBlockChapter(chapterId: string) {
  return useIdempotentChapterMutation<ChapterVersionInput>(
    chapterId,
    'block',
    (input, idempotencyKey) =>
      postApiChaptersChapterIdBlock(
        chapterId,
        input satisfies ChapterVersionRequest,
        { headers: { 'Idempotency-Key': idempotencyKey } }
      )
  );
}

/**
 * Feature #52 report flow (FR-108): files a report with a neutral reason code and optional
 * referenced message ids. The ack is shown only to the reporter (FR-112) and never changes the
 * chapter, so no caches are invalidated.
 */
export function useFileChapterReport(chapterId: string) {
  return useMutation({
    mutationKey: ['chapters', chapterId, 'file-report'] as const,
    mutationFn: async (input: { reasonCode: string; messageIds?: readonly string[] }): Promise<ChapterReportAckView> =>
      unwrapData<ChapterReportAckView>(
        await postApiChaptersChapterIdReports(chapterId, {
          reasonCode: input.reasonCode,
          messageIds: input.messageIds && input.messageIds.length > 0 ? [...input.messageIds] : null
        } satisfies FileChapterReportRequest)
      )
  });
}

/**
 * Feature #54 (FR-301/302): submits the optional private completion feedback. Keys are
 * generated per user ACTION (review M2): re-choosing an earlier answer produces a fresh key,
 * so the server supersedes atomically and the ack reflects the latest answer — it can never
 * replay an older stored result. A retry of the same choice after a failed attempt reuses
 * that attempt's key (exactly-once on unknown network results). The ack echoes only the
 * caller's own state — no endpoint exists to read anyone's answers, and none is invented.
 */
export function useSubmitChapterFeedback(chapterId: string) {
  const actions = useActionIdempotencyKey<ChapterFeedbackChoice>((a, b) => a === b);

  return useMutation({
    mutationKey: ['chapters', chapterId, 'submit-feedback'] as const,
    mutationFn: async (choice: ChapterFeedbackChoice): Promise<ChapterFeedbackAckView> =>
      unwrapData<ChapterFeedbackAckView>(
        await putApiChaptersChapterIdFeedback(
          chapterId,
          { choice },
          { headers: { 'Idempotency-Key': actions.keyFor(choice) } }
        )
      ),
    onSuccess: () => actions.reset()
  });
}

/**
 * Feature #53 (FR-204/205): persists the opt-in reminder settings. The server answers with the
 * authoritative ReminderSettingsView; both the settings and the delivered-items caches are
 * reconciled so a freshly opted-out participant never keeps rendering stale reminders.
 */
export function useSaveReminderSettings() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationKey: ['reminders', 'save-settings'] as const,
    mutationFn: async (request: SaveReminderSettingsRequest): Promise<ReminderSettingsView> =>
      unwrapData<ReminderSettingsView>(await putApiRemindersSettings(request)),
    onSettled: () =>
      Promise.all([
        queryClient.refetchQueries({ queryKey: queryKeys.reminderSettings }),
        queryClient.refetchQueries({ queryKey: queryKeys.reminders })
      ])
  });
}
