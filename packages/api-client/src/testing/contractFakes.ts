import type {
  AdminWorldView,
  CatalogItem,
  CatalogResponse,
  PurchaseView,
  SessionInfo,
  WorldView
} from '../generated/model';

/**
 * Synthetic contract fixtures shared by unit tests and Playwright route mocks.
 * Mirrors the approved contracts/openapi.json invariants and the 001 domain:
 * proposal never debits but bumps the world version, confirmation debits exactly once,
 * only the other participant confirms, no negative budget. Never used against a real
 * backend and never contains real user data.
 */

export const DEMO_WORLD_ID = 'demo-world-1';
export const SYNTHETIC_USERS = ['alice', 'bob', 'mallory', 'admin'] as const;
export type SyntheticUser = (typeof SYNTHETIC_USERS)[number];

export const INITIAL_BUDGET = 1000;

export const CATALOG: CatalogItem[] = [
  { itemId: 'groceries', cost: 80, name: { ru: 'Продукты', en: 'Groceries' } },
  { itemId: 'flowers', cost: 120, name: { ru: 'Цветы', en: 'Flowers' } },
  { itemId: 'board-game', cost: 150, name: { ru: 'Настольная игра', en: 'Board game' } }
];

export function catalogResponse(): CatalogResponse {
  return { items: CATALOG.map((item) => ({ ...item })) };
}

export function createSession(userName: string): SessionInfo {
  return {
    userName,
    isAuthenticated: true,
    roles: userName === 'admin' ? ['admin'] : []
  };
}

export function createWorld(budget = INITIAL_BUDGET): WorldView {
  return {
    worldId: DEMO_WORLD_ID,
    version: 1,
    budget,
    currency: 'DV',
    participants: [
      { userName: 'alice', displayName: { ru: 'Алиса', en: 'Alice' } },
      { userName: 'bob', displayName: { ru: 'Боб', en: 'Bob' } }
    ],
    inventory: [],
    createdAtUtc: '2026-01-01T09:00:00Z'
  };
}

export type ContractStatus = 200 | 201 | 400 | 401 | 403 | 404 | 409;

export interface ContractReply<T> {
  status: ContractStatus;
  body: T;
}

export interface ProposeCommand {
  worldId: string;
  itemId: string;
  quantity: number;
  note?: string | null;
  proposedBy: string;
  idempotencyKey: string;
}

export interface ConfirmCommand {
  worldId: string;
  purchaseId: string;
  confirmedBy: string;
  idempotencyKey: string;
}

export class ContractState {
  world: WorldView;
  purchases: PurchaseView[] = [];
  private readonly proposalsByIdempotencyKey = new Map<string, PurchaseView>();
  private readonly confirmsByIdempotencyKey = new Map<string, PurchaseView>();
  private sequence = 0;

  constructor(budget = INITIAL_BUDGET) {
    this.world = createWorld(budget);
  }

  isParticipant(worldId: string, userName: string): boolean {
    return (
      worldId === this.world.worldId &&
      this.world.participants.some((participant) => participant.userName === userName)
    );
  }

  propose(command: ProposeCommand): ContractReply<PurchaseView> {
    if (command.worldId !== this.world.worldId) {
      return { status: 404, body: problem('Not Found', 'World not found.', 404) as unknown as PurchaseView };
    }
    if (!this.isParticipant(command.worldId, command.proposedBy)) {
      return { status: 403, body: problem('Forbidden', 'Participant only.', 403) as unknown as PurchaseView };
    }

    const existing = this.proposalsByIdempotencyKey.get(command.idempotencyKey);
    if (existing) {
      return { status: 201, body: { ...existing } };
    }

    const item = CATALOG.find((entry) => entry.itemId === command.itemId);
    if (!item || command.quantity < 1 || command.quantity > 10) {
      return {
        status: 400,
        body: problem('Bad Request', 'Unknown catalog item or invalid quantity.', 400) as unknown as PurchaseView
      };
    }

    const totalCost = item.cost * command.quantity;
    // The real API accepts a proposal that exceeds the budget (a proposal never debits);
    // the insufficient-budget conflict is raised at confirmation time instead.

    this.sequence += 1;
    // A proposal never debits, but it does advance the world version (matching the real domain).
    this.world = { ...this.world, version: this.world.version + 1 };
    const purchase: PurchaseView = {
      purchaseId: `00000000-0000-4000-8000-${String(this.sequence).padStart(12, '0')}`,
      worldId: this.world.worldId,
      itemId: item.itemId,
      quantity: command.quantity,
      unitCost: item.cost,
      totalCost,
      status: 'proposed',
      proposedBy: command.proposedBy,
      confirmedBy: null,
      note: command.note ?? null,
      createdAtUtc: '2026-01-01T10:00:00Z',
      confirmedAtUtc: null,
      // Purchase aggregate version as observed on the real stack: 1 when proposed, 2 when confirmed.
      version: 1
    };
    this.purchases.push(purchase);
    this.proposalsByIdempotencyKey.set(command.idempotencyKey, purchase);
    return { status: 201, body: { ...purchase } };
  }

  confirm(command: ConfirmCommand): ContractReply<PurchaseView> {
    if (command.worldId !== this.world.worldId) {
      return { status: 404, body: problem('Not Found', 'World not found.', 404) as unknown as PurchaseView };
    }
    if (!this.isParticipant(command.worldId, command.confirmedBy)) {
      return { status: 403, body: problem('Forbidden', 'Participant only.', 403) as unknown as PurchaseView };
    }

    // Idempotent retry with the same key returns the stored result.
    const alreadyConfirmed = this.confirmsByIdempotencyKey.get(command.idempotencyKey);
    if (alreadyConfirmed) {
      return { status: 200, body: { ...alreadyConfirmed } };
    }

    const purchase = this.purchases.find((entry) => entry.purchaseId === command.purchaseId);
    if (!purchase) {
      return { status: 404, body: problem('Not Found', 'Purchase not found.', 404) as unknown as PurchaseView };
    }
    if (purchase.proposedBy === command.confirmedBy) {
      // Domain rule: only the other participant may confirm -> conflict, not authorization.
      return {
        status: 409,
        body: problem('Conflict', 'Only the partner may confirm this purchase.', 409) as unknown as PurchaseView
      };
    }
    if (purchase.status === 'confirmed') {
      // A new idempotency key cannot confirm an already confirmed purchase.
      return {
        status: 409,
        body: problem('Conflict', 'Purchase is already confirmed.', 409) as unknown as PurchaseView
      };
    }
    if (purchase.totalCost > this.world.budget) {
      // The budget guard lives on confirmation (the only debit), exactly like the real domain.
      return {
        status: 409,
        body: problem('Conflict', 'Insufficient shared budget.', 409) as unknown as PurchaseView
      };
    }

    this.world = {
      ...this.world,
      version: this.world.version + 1,
      budget: this.world.budget - purchase.totalCost,
      inventory: this.mergeInventory(purchase)
    };

    const confirmed: PurchaseView = {
      ...purchase,
      status: 'confirmed',
      confirmedBy: command.confirmedBy,
      confirmedAtUtc: '2026-01-01T10:05:00Z',
      version: 2
    };
    this.purchases = this.purchases.map((entry) => (entry.purchaseId === confirmed.purchaseId ? confirmed : entry));
    this.confirmsByIdempotencyKey.set(command.idempotencyKey, confirmed);
    return { status: 200, body: { ...confirmed } };
  }

  adminView(): AdminWorldView[] {
    return [
      {
        worldId: this.world.worldId,
        version: this.world.version,
        budget: this.world.budget,
        participants: this.world.participants.map((participant) => participant.userName),
        purchases: this.purchases.map((purchase) => ({ ...purchase }))
      }
    ];
  }

  private mergeInventory(purchase: PurchaseView): WorldView['inventory'] {
    const inventory = this.world.inventory.map((entry) => ({ ...entry }));
    const existing = inventory.find((entry) => entry.itemId === purchase.itemId);
    if (existing) {
      existing.quantity += purchase.quantity;
      return inventory;
    }
    return [...inventory, { itemId: purchase.itemId, quantity: purchase.quantity }];
  }
}

export function problem(title: string, detail: string, status: number) {
  return { title, status, detail, traceId: null, errors: null };
}
