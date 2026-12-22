import { describe, expect, it, vi } from 'vitest';
import type Phaser from 'phaser';
import {
	FIRST_HOME_ROOM_UPGRADE_DRAWERS,
	FIRST_HOME_ROOM_UPGRADE_ITEM_IDS,
	drawFirstHomeRoomUpgrade,
	type FirstHomeRoomUpgradeItemId
} from './FirstHomeRoomUpgrades';

const DRAW_METHODS = [
	'fillStyle',
	'lineStyle',
	'fillEllipse',
	'fillRoundedRect',
	'fillRect',
	'strokeRoundedRect',
	'lineBetween',
	'fillCircle'
] as const;

interface GraphicsSpy {
	graphics: Phaser.GameObjects.Graphics;
	calls: Array<{ method: string; args: unknown[] }>;
}

function createGraphicsSpy(): GraphicsSpy {
	const calls: Array<{ method: string; args: unknown[] }> = [];
	const graphics: Record<string, unknown> = {};

	for (const method of DRAW_METHODS) {
		graphics[method] = vi.fn((...args: unknown[]) => {
			calls.push({ method, args });
			return graphics;
		});
	}

	return {
		graphics: graphics as unknown as Phaser.GameObjects.Graphics,
		calls
	};
}

describe('FirstHomeRoomUpgrades', () => {
	it('keys exactly the approved procedural upgrade IDs', () => {
		expect(FIRST_HOME_ROOM_UPGRADE_ITEM_IDS).toEqual([
			'bed',
			'sofa',
			'table-kitchen',
			'game-console',
			'weekend-trip'
		]);
		expect(Object.keys(FIRST_HOME_ROOM_UPGRADE_DRAWERS)).toEqual(
			FIRST_HOME_ROOM_UPGRADE_ITEM_IDS
		);
	});

	it.each(FIRST_HOME_ROOM_UPGRADE_ITEM_IDS)('draws the %s primitive with its palette', (itemId) => {
		const paletteById: Record<FirstHomeRoomUpgradeItemId, number[]> = {
			bed: [0x6f8291, 0xe8ded2, 0x5b4437],
			sofa: [0x7a5a46, 0x9a765d, 0x543a2e],
			'table-kitchen': [0xb58a5d, 0xd8c3a5, 0x5d4433],
			'game-console': [0x28333b, 0xd7e2dc, 0xbf6b4a],
			'weekend-trip': [0xf0d9ad, 0x5c7d78, 0xb95f4a]
		};
		const spy = createGraphicsSpy();

		expect(drawFirstHomeRoomUpgrade(itemId, spy.graphics)).toBe(true);

		const fillColors = spy.calls
			.filter(({ method }) => method === 'fillStyle')
			.map(({ args }) => args[0]);
		expect(spy.calls.length).toBeGreaterThan(0);
		expect(fillColors).toEqual(expect.arrayContaining(paletteById[itemId]));
	});

	it('is deterministic and does not clear or replace caller-owned graphics', () => {
		const first = createGraphicsSpy();
		const second = createGraphicsSpy();

		drawFirstHomeRoomUpgrade('bed', first.graphics);
		drawFirstHomeRoomUpgrade('bed', second.graphics);

		expect(first.calls).toEqual(second.calls);
		expect(first.calls.some(({ method }) => method === 'clear')).toBe(false);
	});

	it('safely ignores missing graphics and unknown item IDs', () => {
		const spy = createGraphicsSpy();

		for (const itemId of FIRST_HOME_ROOM_UPGRADE_ITEM_IDS) {
			expect(drawFirstHomeRoomUpgrade(itemId, null)).toBe(false);
			expect(drawFirstHomeRoomUpgrade(itemId, undefined)).toBe(false);
		}

		expect(drawFirstHomeRoomUpgrade('reserve', spy.graphics)).toBe(false);
		expect(drawFirstHomeRoomUpgrade('not-approved', spy.graphics)).toBe(false);
		expect(spy.calls).toEqual([]);
	});

	it('supports a caller-provided placement box', () => {
		const spy = createGraphicsSpy();
		const placement = { x: 20, y: 30, width: 100, height: 60 };

		drawFirstHomeRoomUpgrade('weekend-trip', spy.graphics, placement);

		expect(
			spy.calls.some(
				({ method, args }) =>
					(method === 'fillRoundedRect' || method === 'strokeRoundedRect') &&
					args[0] === placement.x + 8 &&
					args[1] === placement.y + 4
			)
		).toBe(true);
	});
});
