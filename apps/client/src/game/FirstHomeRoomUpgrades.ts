import type Phaser from 'phaser';

export const FIRST_HOME_ROOM_UPGRADE_ITEM_IDS = [
	'bed',
	'sofa',
	'table-kitchen',
	'game-console',
	'weekend-trip'
] as const;

export type FirstHomeRoomUpgradeItemId = (typeof FIRST_HOME_ROOM_UPGRADE_ITEM_IDS)[number];

export interface FirstHomeRoomUpgradePlacement {
	x: number;
	y: number;
	width: number;
	height: number;
}

export type FirstHomeRoomUpgradeGraphics = Phaser.GameObjects.Graphics | null | undefined;

export type FirstHomeRoomUpgradeDrawer = (
	graphics: FirstHomeRoomUpgradeGraphics,
	placement?: Readonly<FirstHomeRoomUpgradePlacement>
) => boolean;

export const FIRST_HOME_ROOM_UPGRADE_PLACEMENTS: Readonly<
	Record<FirstHomeRoomUpgradeItemId, Readonly<FirstHomeRoomUpgradePlacement>>
> = {
	bed: { x: 76, y: 168, width: 152, height: 82 },
	sofa: { x: 270, y: 168, width: 150, height: 72 },
	'table-kitchen': { x: 472, y: 184, width: 116, height: 92 },
	'game-console': { x: 274, y: 44, width: 120, height: 76 },
	'weekend-trip': { x: 502, y: 42, width: 58, height: 44 }
};

export function drawBed(
	graphics: FirstHomeRoomUpgradeGraphics,
	placement: Readonly<FirstHomeRoomUpgradePlacement> = FIRST_HOME_ROOM_UPGRADE_PLACEMENTS.bed
): boolean {
	if (!graphics) return false;

	const { x, y, width, height } = placement;
	graphics.fillStyle(0x241c18, 0.42);
	graphics.fillEllipse(x + width * 0.52, y + height * 0.88, width * 0.9, height * 0.18);

	graphics.fillStyle(0x5b4437, 1);
	graphics.fillRoundedRect(x + width * 0.05, y + height * 0.18, width * 0.9, height * 0.68, 6);
	graphics.fillRect(x + width * 0.12, y + height * 0.78, width * 0.05, height * 0.12);
	graphics.fillRect(x + width * 0.83, y + height * 0.78, width * 0.05, height * 0.12);
	graphics.fillRoundedRect(x + width * 0.02, y + height * 0.12, width * 0.2, height * 0.67, 5);

	graphics.fillStyle(0xe8ded2, 1);
	graphics.fillRoundedRect(x + width * 0.09, y + height * 0.3, width * 0.82, height * 0.5, 5);

	graphics.fillStyle(0x6f8291, 1);
	graphics.fillRoundedRect(x + width * 0.23, y + height * 0.35, width * 0.66, height * 0.43, 5);
	graphics.fillStyle(0x6f8291, 0.72);
	graphics.fillRoundedRect(x + width * 0.3, y + height * 0.4, width * 0.52, height * 0.31, 4);

	graphics.fillStyle(0xe8ded2, 1);
	graphics.fillRoundedRect(x + width * 0.12, y + height * 0.35, width * 0.2, height * 0.21, 4);
	graphics.fillStyle(0xffffff, 0.2);
	graphics.fillRoundedRect(x + width * 0.34, y + height * 0.42, width * 0.42, height * 0.06, 2);

	graphics.lineStyle(2, 0x5b4437, 0.7);
	graphics.lineBetween(x + width * 0.24, y + height * 0.64, x + width * 0.86, y + height * 0.64);
	return true;
}

export function drawSofa(
	graphics: FirstHomeRoomUpgradeGraphics,
	placement: Readonly<FirstHomeRoomUpgradePlacement> = FIRST_HOME_ROOM_UPGRADE_PLACEMENTS.sofa
): boolean {
	if (!graphics) return false;

	const { x, y, width, height } = placement;
	graphics.fillStyle(0x241c18, 0.42);
	graphics.fillEllipse(x + width * 0.5, y + height * 0.88, width * 0.86, height * 0.14);

	graphics.fillStyle(0x543a2e, 1);
	graphics.fillRoundedRect(x + width * 0.06, y + height * 0.27, width * 0.88, height * 0.61, 7);
	graphics.fillRect(x + width * 0.15, y + height * 0.83, width * 0.06, height * 0.1);
	graphics.fillRect(x + width * 0.79, y + height * 0.83, width * 0.06, height * 0.1);

	graphics.fillStyle(0x7a5a46, 1);
	graphics.fillRoundedRect(x + width * 0.11, y + height * 0.16, width * 0.78, height * 0.44, 8);
	graphics.fillRoundedRect(x + width * 0.03, y + height * 0.38, width * 0.15, height * 0.42, 6);
	graphics.fillRoundedRect(x + width * 0.82, y + height * 0.38, width * 0.15, height * 0.42, 6);

	graphics.fillStyle(0x9a765d, 1);
	graphics.fillRoundedRect(x + width * 0.17, y + height * 0.38, width * 0.66, height * 0.3, 5);
	graphics.lineStyle(2, 0x543a2e, 0.72);
	graphics.lineBetween(x + width * 0.5, y + height * 0.4, x + width * 0.5, y + height * 0.67);
	return true;
}

export function drawTable(
	graphics: FirstHomeRoomUpgradeGraphics,
	placement: Readonly<FirstHomeRoomUpgradePlacement> = FIRST_HOME_ROOM_UPGRADE_PLACEMENTS[
		'table-kitchen'
	]
): boolean {
	if (!graphics) return false;

	const { x, y, width, height } = placement;
	graphics.fillStyle(0x241c18, 0.38);
	graphics.fillEllipse(x + width * 0.5, y + height * 0.88, width * 0.86, height * 0.14);

	graphics.fillStyle(0xd8c3a5, 1);
	graphics.fillRoundedRect(x + width * 0.58, y + height * 0.08, width * 0.34, height * 0.56, 4);
	graphics.fillStyle(0x5d4433, 1);
	graphics.fillRoundedRect(x + width * 0.62, y + height * 0.15, width * 0.26, height * 0.38, 2);
	graphics.fillCircle(x + width * 0.67, y + height * 0.35, Math.max(1.5, width * 0.018));
	graphics.fillCircle(x + width * 0.84, y + height * 0.35, Math.max(1.5, width * 0.018));

	graphics.fillStyle(0x5d4433, 1);
	graphics.fillRect(x + width * 0.13, y + height * 0.5, width * 0.07, height * 0.39);
	graphics.fillRect(x + width * 0.51, y + height * 0.5, width * 0.07, height * 0.39);
	graphics.fillStyle(0xb58a5d, 1);
	graphics.fillRoundedRect(x + width * 0.03, y + height * 0.4, width * 0.63, height * 0.15, 4);
	graphics.fillStyle(0xd8c3a5, 0.45);
	graphics.fillRoundedRect(x + width * 0.09, y + height * 0.43, width * 0.5, height * 0.035, 2);
	return true;
}

export function drawConsole(
	graphics: FirstHomeRoomUpgradeGraphics,
	placement: Readonly<FirstHomeRoomUpgradePlacement> = FIRST_HOME_ROOM_UPGRADE_PLACEMENTS[
		'game-console'
	]
): boolean {
	if (!graphics) return false;

	const { x, y, width, height } = placement;
	graphics.fillStyle(0x1d1813, 0.3);
	graphics.fillEllipse(x + width * 0.5, y + height * 0.89, width * 0.86, height * 0.13);

	graphics.fillStyle(0x28333b, 1);
	graphics.fillRoundedRect(x + width * 0.08, y + height * 0.04, width * 0.84, height * 0.55, 5);
	graphics.fillStyle(0xd7e2dc, 1);
	graphics.fillRoundedRect(x + width * 0.14, y + height * 0.11, width * 0.72, height * 0.4, 3);

	graphics.fillStyle(0x5c7d78, 0.55);
	graphics.fillRoundedRect(x + width * 0.19, y + height * 0.3, width * 0.34, height * 0.15, 3);
	graphics.fillStyle(0x28333b, 0.78);
	graphics.fillRoundedRect(x + width * 0.58, y + height * 0.18, width * 0.2, height * 0.09, 2);
	graphics.fillStyle(0xbf6b4a, 1);
	graphics.fillCircle(x + width * 0.73, y + height * 0.43, Math.max(2, width * 0.025));

	graphics.fillStyle(0x28333b, 1);
	graphics.fillRoundedRect(x + width * 0.12, y + height * 0.7, width * 0.76, height * 0.1, 2);
	graphics.fillRoundedRect(x + width * 0.26, y + height * 0.73, width * 0.48, height * 0.13, 3);
	graphics.fillStyle(0xd7e2dc, 0.75);
	graphics.fillRect(x + width * 0.55, y + height * 0.77, width * 0.13, height * 0.025);
	return true;
}

export function drawPostcard(
	graphics: FirstHomeRoomUpgradeGraphics,
	placement: Readonly<FirstHomeRoomUpgradePlacement> = FIRST_HOME_ROOM_UPGRADE_PLACEMENTS[
		'weekend-trip'
	]
): boolean {
	if (!graphics) return false;

	const { x, y, width, height } = placement;
	const horizontalInset = Math.min(8, width * 0.14);
	const verticalInset = Math.min(4, height * 0.09);
	const cardWidth = width - horizontalInset * 2;
	const cardHeight = height - verticalInset * 2;

	graphics.fillStyle(0x1d1813, 0.28);
	graphics.fillRoundedRect(
		x + horizontalInset + 2,
		y + verticalInset + 3,
		cardWidth,
		cardHeight,
		3
	);
	graphics.fillStyle(0xf0d9ad, 1);
	graphics.fillRoundedRect(x + horizontalInset, y + verticalInset, cardWidth, cardHeight, 3);
	graphics.lineStyle(2, 0x5c7d78, 1);
	graphics.strokeRoundedRect(x + horizontalInset, y + verticalInset, cardWidth, cardHeight, 3);

	graphics.fillStyle(0x5c7d78, 1);
	graphics.fillRoundedRect(
		x + horizontalInset + 4,
		y + verticalInset + cardHeight * 0.42,
		cardWidth - 8,
		cardHeight * 0.44,
		2
	);
	graphics.fillStyle(0xb95f4a, 1);
	graphics.fillCircle(
		x + horizontalInset + cardWidth * 0.72,
		y + verticalInset + cardHeight * 0.3,
		Math.max(2.5, Math.min(width, height) * 0.07)
	);
	graphics.fillStyle(0xf0d9ad, 0.95);
	graphics.fillCircle(
		x + horizontalInset + cardWidth * 0.28,
		y + verticalInset + cardHeight * 0.67,
		Math.max(1.5, Math.min(width, height) * 0.035)
	);

	graphics.fillStyle(0xb95f4a, 1);
	graphics.fillCircle(x + width * 0.5, y + verticalInset + 1, 2);
	return true;
}

export const FIRST_HOME_ROOM_UPGRADE_DRAWERS: Readonly<
	Record<FirstHomeRoomUpgradeItemId, FirstHomeRoomUpgradeDrawer>
> = {
	bed: drawBed,
	sofa: drawSofa,
	'table-kitchen': drawTable,
	'game-console': drawConsole,
	'weekend-trip': drawPostcard
};

export function drawFirstHomeRoomUpgrade(
	itemId: string,
	graphics: FirstHomeRoomUpgradeGraphics,
	placement?: Readonly<FirstHomeRoomUpgradePlacement>
): boolean {
	if (!graphics || !FIRST_HOME_ROOM_UPGRADE_ITEM_IDS.includes(itemId as FirstHomeRoomUpgradeItemId)) {
		return false;
	}

	const drawer = FIRST_HOME_ROOM_UPGRADE_DRAWERS[itemId as FirstHomeRoomUpgradeItemId];
	return placement ? drawer(graphics, placement) : drawer(graphics);
}
