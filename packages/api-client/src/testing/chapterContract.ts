import type {
	ChapterCatalogItemView,
	ChapterFinishRequestView,
	ChapterMutationView,
	ChapterProposalView,
	ChapterView,
	ChapterWishView,
	InventoryItemView,
	WorldView
} from '../generated/model';

export const FIRST_HOME_CHAPTER_ID = 'first-home-alice-bob';

export const FIRST_HOME_CATALOG: ChapterCatalogItemView[] = [
	{ itemId: 'bed', price: 350, name: { ru: 'Удобная кровать', en: 'Comfortable bed' }, description: { ru: 'Обновляет спальное место.', en: 'Upgrades the sleeping area.' }, scenePosition: 'sleeping-area', ordering: 1 },
	{ itemId: 'sofa', price: 300, name: { ru: 'Диван', en: 'Sofa for shared evenings' }, description: { ru: 'Обновляет место для отдыха вдвоём.', en: 'Upgrades the shared sitting area.' }, scenePosition: 'sitting-area', ordering: 2 },
	{ itemId: 'table-kitchen', price: 200, name: { ru: 'Стол и кухня', en: 'Table and kitchen set' }, description: { ru: 'Обновляет место для еды.', en: 'Upgrades the dining area.' }, scenePosition: 'dining-area', ordering: 3 },
	{ itemId: 'game-console', price: 400, name: { ru: 'Игровая приставка', en: 'Game console' }, description: { ru: 'Добавляет уголок для развлечений.', en: 'Adds an entertainment corner.' }, scenePosition: 'entertainment-corner', ordering: 4 },
	{ itemId: 'weekend-trip', price: 450, name: { ru: 'Поездка на выходные', en: 'Weekend trip voucher' }, description: { ru: 'Добавляет открытку на доску воспоминаний; отдельной поездки в этой главе нет.', en: 'Pins a postcard to the memory board; this slice does not include travel gameplay.' }, scenePosition: 'memory-board', ordering: 5 },
	{ itemId: 'reserve', price: 0, name: { ru: 'Оставить в запасе', en: 'Keep coins in reserve' }, description: { ru: 'Сохранить игровой бюджет намеренно; предмет в инвентарь не добавляется.', en: 'Intentionally save the game budget; no inventory item is added.' }, scenePosition: null, ordering: 6 }
];

export interface ChapterCommand {
	actor: string;
	expectedVersion: number;
	idempotencyKey: string;
}

export interface ChapterMockReply {
	status: 200 | 201 | 400 | 403 | 404 | 409;
	body: ChapterMutationView | Record<string, unknown>;
}

const problem = (status: number, title: string, detail: string) => ({ title, status, detail, traceId: null, errors: null });
const clone = <T>(value: T): T => structuredClone(value);

export class ChapterContractState {
	private version = 1;
	private balance = 1000;
	private lifecycle = 'arrival';
	private inventory: InventoryItemView[] = [];
	private proposals: ChapterProposalView[] = [];
	private wishes = new Map<string, ChapterWishView>();
	private finishRequest: ChapterFinishRequestView | null = null;
	private keepsake: ChapterView['keepsake'] = null;
	private idempotency = new Map<string, ChapterMutationView>();
	private sequence = 0;

	isParticipant(chapterId: string, userName: string): boolean {
		return chapterId === FIRST_HOME_CHAPTER_ID && (userName === 'alice' || userName === 'bob');
	}

	worldView(): WorldView {
		return {
			worldId: FIRST_HOME_CHAPTER_ID,
			version: this.version,
			budget: this.balance,
			currency: 'DV',
			participants: [
				{ userName: 'alice', displayName: { ru: 'Алиса', en: 'Alice' } },
				{ userName: 'bob', displayName: { ru: 'Боб', en: 'Bob' } }
			],
			inventory: clone(this.inventory),
			createdAtUtc: '2026-01-01T09:00:00Z',
			scenarioId: 'first-home'
		};
	}

	view(actor: string): ChapterView | null {
		if (!this.isParticipant(FIRST_HOME_CHAPTER_ID, actor) || this.lifecycle === 'ended') return null;
		const selfId = actor === 'alice' ? 'participant-alice' : 'participant-bob';
		const partner = actor === 'alice' ? 'bob' : 'alice';
		const partnerId = partner === 'alice' ? 'participant-alice' : 'participant-bob';
		const ownWish = this.wishes.get(actor) ?? null;
		const partnerWish = this.wishes.get(partner) ?? null;
		const bothRevealed = this.wishes.size === 2 && [...this.wishes.values()].every((wish) => wish.status === 'revealed');
		const pendingProposal = this.proposals.find((proposal) => proposal.status === 'pending');
		const pendingFinish = this.finishRequest?.status === 'pending' ? this.finishRequest : null;
		const validActions: string[] = [];
		if (this.lifecycle !== 'completed' && this.lifecycle !== 'ended') validActions.push('exit');
		if (this.lifecycle === 'arrival' || (this.lifecycle === 'wishes' && !ownWish)) validActions.push('submit-wishes');
		if (this.lifecycle === 'wishes' && ownWish?.status === 'submitted') validActions.push('withdraw-wishes');
		if (this.lifecycle === 'decisions' && !pendingProposal && !pendingFinish) {
			validActions.push('propose', 'request-finish');
		}
		if (pendingProposal && !pendingFinish) {
			validActions.push(...(pendingProposal.proposedBy === actor
				? ['withdraw-proposal']
				: ['confirm-proposal', 'decline-proposal', 'suggest-alternative']));
		}
		if (pendingFinish) {
			validActions.push('withdraw-finish');
			if (pendingFinish.requestedByParticipantId !== selfId) validActions.push('agree-finish');
		}

		return {
			chapterId: FIRST_HOME_CHAPTER_ID,
			scenarioId: 'first-home',
			scenarioVersion: 1,
			scenarioSnapshotHash: 'mock-first-home-v1',
			version: this.version,
			lifecycle: this.lifecycle,
			balance: this.balance,
			currency: 'DV',
			createdAtUtc: '2026-01-01T09:00:00Z',
			completedAtUtc: this.lifecycle === 'completed' ? '2026-01-01T11:00:00Z' : null,
			endedAtUtc: null,
			self: {
				userName: actor,
				participantId: selfId,
				wish: ownWish ? clone(ownWish) : null,
				validActions
			},
			partner: {
				userName: partner,
				participantId: partnerId,
				wishStatus: partnerWish?.status ?? null,
				hasSubmittedWishes: partnerWish?.status === 'submitted' || partnerWish?.status === 'revealed'
			},
			participants: [
				{ userName: 'alice', participantId: 'participant-alice', displayName: { ru: 'Алиса', en: 'Alice' }, order: 0 },
				{ userName: 'bob', participantId: 'participant-bob', displayName: { ru: 'Боб', en: 'Bob' }, order: 1 }
			],
			inventory: clone(this.inventory),
			catalog: clone(FIRST_HOME_CATALOG),
			revealedWishes: bothRevealed ? [...this.wishes.values()].map(clone) : [],
			proposals: clone(this.proposals),
			finishRequest: this.finishRequest ? clone(this.finishRequest) : null,
			keepsake: this.keepsake ? clone(this.keepsake) : null
		};
	}

	submitWishes(command: ChapterCommand & { selectionIds: string[]; reserveBudget: boolean; reasons: Record<string, string>; draftVersion: number }): ChapterMockReply {
		const replay = this.replay(command, 'submit-wishes');
		if (replay) return replay;
		const current = this.check(command);
		if (current) return current;
		const validIds = new Set(FIRST_HOME_CATALOG.map((item) => item.itemId));
		if ((command.reserveBudget && command.selectionIds.length > 0) || (!command.reserveBudget && (command.selectionIds.length < 1 || command.selectionIds.length > 2)) || command.selectionIds.some((itemId) => !validIds.has(itemId) || itemId === 'reserve') || new Set(command.selectionIds).size !== command.selectionIds.length) {
			return { status: 400, body: problem(400, 'Bad Request', 'Choose up to two distinct wishes or reserve.') };
		}
		const participantId = command.actor === 'alice' ? 'participant-alice' : 'participant-bob';
		this.wishes.set(command.actor, {
			participantId,
			selectionIds: [...command.selectionIds],
			reserveBudget: command.reserveBudget,
			reasons: { ...command.reasons },
			status: 'submitted',
			draftVersion: command.draftVersion,
			submittedAtUtc: '2026-01-01T10:00:00Z',
			revealedAtUtc: null
		});
		this.bump();
		this.lifecycle = 'wishes';
		if (this.wishes.size === 2 && [...this.wishes.values()].every((wish) => wish.status === 'submitted')) {
			for (const wish of this.wishes.values()) {
				wish.status = 'revealed';
				wish.revealedAtUtc = '2026-01-01T10:05:00Z';
			}
			this.lifecycle = 'decisions';
		}
		return this.record(command, 'submit-wishes', 200);
	}

	withdrawWishes(command: ChapterCommand): ChapterMockReply {
		const replay = this.replay(command, 'withdraw-wishes');
		if (replay) return replay;
		const invalid = this.check(command);
		if (invalid) return invalid;
		const wish = this.wishes.get(command.actor);
		if (!wish || wish.status === 'revealed') return { status: 409, body: problem(409, 'Conflict', 'Wishes cannot be withdrawn after reveal.') };
		this.wishes.delete(command.actor);
		this.lifecycle = 'wishes';
		this.bump();
		return this.record(command, 'withdraw-wishes', 200);
	}

	propose(command: ChapterCommand & { itemId: string; quantity: number }): ChapterMockReply {
		const replay = this.replay(command, 'propose');
		if (replay) return replay;
		const invalid = this.check(command);
		if (invalid) return invalid;
		if (this.lifecycle !== 'decisions' || this.proposals.some((proposal) => proposal.status === 'pending')) return { status: 409, body: problem(409, 'Conflict', 'A pending proposal already exists or decisions are unavailable.') };
		const item = FIRST_HOME_CATALOG.find((entry) => entry.itemId === command.itemId);
		if (!item || item.itemId === 'reserve' || command.quantity !== 1 || this.inventory.some((entry) => entry.itemId === item.itemId) || item.price > this.balance) return { status: 400, body: problem(400, 'Bad Request', 'The item cannot be proposed.') };
		this.bump();
		this.sequence += 1;
		this.proposals.push({
			proposalId: `00000000-0000-4000-8000-${String(this.sequence).padStart(12, '0')}`,
			itemId: item.itemId,
			quantity: 1,
			unitPrice: item.price,
			totalCost: item.price,
			proposedBy: command.actor,
			expectedWorldVersion: command.expectedVersion,
			status: 'pending',
			resolvedBy: null,
			createdAtUtc: '2026-01-01T10:10:00Z',
			resolvedAtUtc: null
		});
		return this.record(command, 'propose', 201);
	}

	decision(command: ChapterCommand & { proposalId: string; kind: 'confirm' | 'decline' | 'withdraw' | 'suggest-alternative' }): ChapterMockReply {
		const replay = this.replay(command, command.kind);
		if (replay) return replay;
		const invalid = this.check(command);
		if (invalid) return invalid;
		const proposal = this.proposals.find((entry) => entry.proposalId === command.proposalId && entry.status === 'pending');
		if (!proposal) return { status: 404, body: problem(404, 'Not Found', 'Proposal not found.') };
		const isProposer = proposal.proposedBy === command.actor;
		if ((command.kind === 'withdraw') !== isProposer) return { status: 409, body: problem(409, 'Conflict', 'This proposal action is not available to this participant.') };
		if (command.kind === 'confirm') {
			if (proposal.totalCost > this.balance || this.inventory.some((entry) => entry.itemId === proposal.itemId)) return { status: 409, body: problem(409, 'Conflict', 'The purchase cannot be confirmed.') };
			this.balance -= proposal.totalCost;
			this.inventory.push({ itemId: proposal.itemId, quantity: 1 });
			proposal.status = 'confirmed';
		} else if (command.kind === 'withdraw') proposal.status = 'withdrawn';
		else proposal.status = 'declined';
		proposal.resolvedBy = command.actor;
		proposal.resolvedAtUtc = '2026-01-01T10:15:00Z';
		this.bump();
		this.finishRequest = null;
		return this.record(command, command.kind, 200);
	}

	requestFinish(command: ChapterCommand): ChapterMockReply {
		const replay = this.replay(command, 'request-finish');
		if (replay) return replay;
		const invalid = this.check(command);
		if (invalid) return invalid;
		if (this.lifecycle !== 'decisions' || this.proposals.some((proposal) => proposal.status === 'pending') || this.finishRequest) return { status: 409, body: problem(409, 'Conflict', 'Finish is not currently available.') };
		this.bump();
		const participantId = command.actor === 'alice' ? 'participant-alice' : 'participant-bob';
		this.sequence += 1;
		this.finishRequest = {
			finishRequestId: `10000000-0000-4000-8000-${String(this.sequence).padStart(12, '0')}`,
			recapVersion: command.expectedVersion,
			recapHash: `recap-${command.expectedVersion}`,
			requestedByParticipantId: participantId,
			secondAgreedByParticipantId: null,
			status: 'pending',
			requestedAtUtc: '2026-01-01T10:20:00Z',
			resolvedAtUtc: null
		};
		return this.record(command, 'request-finish', 201);
	}

	agreeFinish(command: ChapterCommand): ChapterMockReply {
		const replay = this.replay(command, 'agree-finish');
		if (replay) return replay;
		const invalid = this.check(command);
		if (invalid) return invalid;
		if (!this.finishRequest || this.finishRequest.status !== 'pending') return { status: 409, body: problem(409, 'Conflict', 'No current finish request.') };
		const participantId = command.actor === 'alice' ? 'participant-alice' : 'participant-bob';
		if (this.finishRequest.requestedByParticipantId === participantId) return { status: 409, body: problem(409, 'Conflict', 'Only the partner may agree.') };
		this.finishRequest.secondAgreedByParticipantId = participantId;
		this.finishRequest.status = 'completed';
		this.finishRequest.resolvedAtUtc = '2026-01-01T10:25:00Z';
		this.bump();
		this.lifecycle = 'completed';
		this.keepsake = {
			keepsakeId: '20000000-0000-4000-8000-000000000001',
			finalVersion: this.version,
			finalStateHash: `final-${this.version}`,
			balance: this.balance,
			inventory: Object.fromEntries(this.inventory.map((item) => [item.itemId, item.quantity])),
			title: { ru: 'Наш первый дом', en: 'Our First Home' },
			thumbnailReference: 'first-home-room',
			createdAtUtc: '2026-01-01T10:25:00Z'
		};
		return this.record(command, 'agree-finish', 200);
	}

	withdrawFinish(command: ChapterCommand): ChapterMockReply {
		const replay = this.replay(command, 'withdraw-finish');
		if (replay) return replay;
		const invalid = this.check(command);
		if (invalid) return invalid;
		if (!this.finishRequest) return { status: 409, body: problem(409, 'Conflict', 'No finish request to withdraw.') };
		this.finishRequest = null;
		this.bump();
		return this.record(command, 'withdraw-finish', 200);
	}

	exit(command: ChapterCommand): ChapterMockReply {
		const replay = this.replay(command, 'exit');
		if (replay) return replay;
		const invalid = this.check(command);
		if (invalid) return invalid;
		this.lifecycle = 'ended';
		this.bump();
		return this.record(command, 'exit', 200);
	}

	private check(command: ChapterCommand): ChapterMockReply | null {
		if (!this.isParticipant(FIRST_HOME_CHAPTER_ID, command.actor)) return { status: 403, body: problem(403, 'Forbidden', 'Participant only.') };
		if (command.expectedVersion !== this.version) return { status: 409, body: problem(409, 'Conflict', 'The chapter changed. Refresh and try again.') };
		if (this.lifecycle === 'ended') return { status: 403, body: problem(403, 'Forbidden', 'The chapter has ended.') };
		return null;
	}

	private replay(command: ChapterCommand, operation: string): ChapterMockReply | null {
		const result = this.idempotency.get(`${command.actor}:${operation}:${command.idempotencyKey}`);
		return result ? { status: operation === 'propose' || operation === 'request-finish' ? 201 : 200, body: clone(result) } : null;
	}

	private record(command: ChapterCommand, operation: string, status: 200 | 201): ChapterMockReply {
		const result = { version: this.version };
		this.idempotency.set(`${command.actor}:${operation}:${command.idempotencyKey}`, clone(result));
		return { status, body: result };
	}

	private bump(): void {
		this.version += 1;
	}
}
