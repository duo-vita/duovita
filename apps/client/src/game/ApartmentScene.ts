import Phaser from 'phaser';
import type { Direction, GameBridge } from './types';
import { drawFirstHomeRoomUpgrade } from './FirstHomeRoomUpgrades';
import type { TaskId } from '../stores/gameStore';

interface TaskMarker {
  id: TaskId;
  x: number;
  y: number;
  done: boolean;
  labelKey: string;
  graphics: Phaser.GameObjects.Graphics;
}

const ROOM_WIDTH = 640;
const ROOM_HEIGHT = 360;
const PET_SPEED = 150;
const INTERACT_RADIUS = 64;
const PET_MIN_X = 48;
const PET_MAX_X = 592;
const PET_MIN_Y = 226;
const PET_MAX_Y = 336;

/**
 * Original 2D apartment scene drawn with Phaser Graphics only — no external or copyrighted assets.
 * The pet is moved with arrows/WASD, on-screen buttons or the accessible task list; tasks are
 * completed by pressing E (or the interact button) while standing near the marker.
 */
export class ApartmentScene extends Phaser.Scene {
  private readonly bridge: { current: GameBridge };
  private pet?: Phaser.GameObjects.Container;
  private petX = 320;
  private petY = 290;
  private cursors?: Phaser.Types.Input.Keyboard.CursorKeys;
  private wasd?: Record<'up' | 'down' | 'left' | 'right' | 'interact', Phaser.Input.Keyboard.Key>;
  private tasks: TaskMarker[] = [];
  private prompt?: Phaser.GameObjects.Text;
  private toast?: Phaser.GameObjects.Text;
  private chapterUpgrades?: Phaser.GameObjects.Graphics;
  private chapterInventoryKey = '';
  private touchDirection: Direction | null = null;
  private touchUntil = 0;
  private interactRequested = false;

  constructor(bridge: { current: GameBridge }) {
    super({ key: 'apartment' });
    this.bridge = bridge;
  }

  create(): void {
    this.cameras.main.setBackgroundColor('#1d1813');
    this.drawRoom();

    const chapterMode = this.bridge.current.mode === 'chapter';
    if (!chapterMode) {
      this.pet = this.createPet(this.petX, this.petY);
      this.tasks = this.createTasks();
    } else {
      this.chapterUpgrades = this.add.graphics().setDepth(7);
      this.syncChapterUpgrades();
    }

    this.cursors = chapterMode ? undefined : this.input.keyboard?.createCursorKeys();
    const keyboard = chapterMode ? undefined : this.input.keyboard;
    if (keyboard) {
      this.wasd = {
        up: keyboard.addKey(Phaser.Input.Keyboard.KeyCodes.W, false),
        down: keyboard.addKey(Phaser.Input.Keyboard.KeyCodes.S, false),
        left: keyboard.addKey(Phaser.Input.Keyboard.KeyCodes.A, false),
        right: keyboard.addKey(Phaser.Input.Keyboard.KeyCodes.D, false),
        interact: keyboard.addKey(Phaser.Input.Keyboard.KeyCodes.E, false)
      };
      // Drop every capture (createCursorKeys captures arrows/space/shift) so Phaser never
      // calls preventDefault on page-level keys: text inputs keep spaces, number inputs keep
      // ArrowUp/ArrowDown, and the page still scrolls with arrows/Space (WCAG 2.1.1).
      keyboard.clearCaptures();
    }

    this.prompt = this.add
      .text(ROOM_WIDTH / 2, ROOM_HEIGHT - 18, '', {
        fontFamily: 'Segoe UI, system-ui, sans-serif',
        fontSize: '14px',
        color: '#f5eee6',
        backgroundColor: '#2a211bcc',
        padding: { x: 10, y: 6 }
      })
      .setOrigin(0.5)
      .setDepth(20);

    this.toast = this.add
      .text(ROOM_WIDTH / 2, 44, '', {
        fontFamily: 'Segoe UI, system-ui, sans-serif',
        fontSize: '14px',
        color: '#e6f3ea',
        backgroundColor: '#1e2f25cc',
        padding: { x: 10, y: 6 }
      })
      .setOrigin(0.5)
      .setDepth(20)
      .setVisible(false);

    if (!chapterMode && !this.bridge.current.reducedMotion) {
      this.tweens.add({
        targets: this.pet,
        y: this.petY - 4,
        duration: 1400,
        yoyo: true,
        repeat: -1,
        ease: 'Sine.inOut'
      });
    }

    this.bridge.current.onReady();
  }

  /** Public API for on-screen controls. */
  move(direction: Direction): void {
    this.touchDirection = direction;
    this.touchUntil = this.time.now + 180;
  }

  /** Public API for the interact button. */
  interact(): void {
    this.interactRequested = true;
  }

  override update(_time: number, delta: number): void {
    if (this.bridge.current.mode === 'chapter') {
      this.syncChapterUpgrades();
      return;
    }
    if (!this.pet) return;
    const seconds = Math.min(delta, 64) / 1000;

    const left = Boolean(this.cursors?.left.isDown || this.wasd?.left.isDown);
    const right = Boolean(this.cursors?.right.isDown || this.wasd?.right.isDown);
    const up = Boolean(this.cursors?.up.isDown || this.wasd?.up.isDown);
    const down = Boolean(this.cursors?.down.isDown || this.wasd?.down.isDown);

    let dx = 0;
    let dy = 0;
    if (left) dx -= 1;
    if (right) dx += 1;
    if (up) dy -= 1;
    if (down) dy += 1;

    if (this.touchDirection && this.time.now < this.touchUntil) {
      if (this.touchDirection === 'left') dx = -1;
      if (this.touchDirection === 'right') dx = 1;
      if (this.touchDirection === 'up') dy = -1;
      if (this.touchDirection === 'down') dy = 1;
    }

    if (dx !== 0 || dy !== 0) {
      this.petX = Phaser.Math.Clamp(this.petX + dx * PET_SPEED * seconds, PET_MIN_X, PET_MAX_X);
      this.petY = Phaser.Math.Clamp(this.petY + dy * PET_SPEED * seconds, PET_MIN_Y, PET_MAX_Y);
      this.pet.setPosition(this.petX, this.petY);
      this.bridge.current.onPetMoved(Math.round(this.petX), Math.round(this.petY));
    }

    const near = this.nearestTask();
    const wantsInteract =
      this.interactRequested ||
      (this.wasd?.interact ? Phaser.Input.Keyboard.JustDown(this.wasd.interact) : false);
    this.interactRequested = false;

    if (near) {
      const label = this.bridge.current.translate(near.labelKey);
      this.prompt?.setText(`${label} — E`);
      if (wantsInteract) this.completeTask(near);
    } else {
      this.prompt?.setText('');
    }
  }

  private nearestTask(): TaskMarker | null {
    if (!this.tasks.length) return null;
    let nearest: TaskMarker | null = null;
    let best = Number.POSITIVE_INFINITY;
    for (const task of this.tasks) {
      if (task.done) continue;
      const distance = Phaser.Math.Distance.Between(this.petX, this.petY, task.x, task.y);
      if (distance < INTERACT_RADIUS && distance < best) {
        best = distance;
        nearest = task;
      }
    }
    return nearest;
  }

  private completeTask(task: TaskMarker): void {
    task.done = true;
    task.graphics.clear();
    task.graphics.fillStyle(0x2f6f4a, 1).fillCircle(task.x, task.y - 26, 9);
    task.graphics.lineStyle(3, 0xe6f3ea, 1).strokePoints([
      new Phaser.Math.Vector2(task.x - 4, task.y - 26),
      new Phaser.Math.Vector2(task.x - 1, task.y - 23),
      new Phaser.Math.Vector2(task.x + 5, task.y - 30)
    ]);

    this.bridge.current.onTaskCompleted(task.id);

    const message = this.bridge.current.translate('world.taskCompleted', {
      task: this.bridge.current.translate(task.labelKey)
    });
    if (this.toast) {
      this.toast.setText(message).setVisible(true).setAlpha(1);
      if (!this.bridge.current.reducedMotion) {
        this.tweens.add({ targets: this.toast, alpha: 0, delay: 1600, duration: 600 });
      } else {
        this.time.delayedCall(2200, () => this.toast?.setVisible(false));
      }
    }
  }

  private drawRoom(): void {
    const g = this.add.graphics();
    g.fillStyle(0x2a211b, 1).fillRect(0, 0, ROOM_WIDTH, 200);
    g.fillStyle(0x3d3028, 1).fillRect(0, 200, ROOM_WIDTH, 160);
    g.fillStyle(0x6b4a3a, 0.5).fillEllipse(320, 290, 320, 96);

    // Window with a night sky and moon.
    g.fillStyle(0x1b2a33, 1).fillRoundedRect(64, 36, 150, 104, 10);
    g.lineStyle(4, 0x8a6a52, 1).strokeRoundedRect(64, 36, 150, 104, 10);
    g.lineStyle(3, 0x8a6a52, 1).lineBetween(139, 36, 139, 140);
    g.fillStyle(0xf4e6c8, 0.9).fillCircle(108, 68, 13);
    g.fillStyle(0xf4e6c8, 0.35).fillCircle(184, 106, 2).fillCircle(160, 60, 1.5);

    const chapterMode = this.bridge.current.mode === 'chapter';
    if (!chapterMode) {
      // Foundation world furniture is intentionally independent from chapter inventory.
      g.fillStyle(0x7a4b3a, 1).fillRoundedRect(258, 152, 176, 58, 14);
      g.fillStyle(0x8d5a46, 1).fillRoundedRect(270, 142, 64, 30, 10).fillRoundedRect(356, 142, 64, 30, 10);
      g.fillStyle(0x5e392c, 1).fillRect(262, 200, 168, 8);
    } else {
      // Move-in boxes are part of the minimal chapter room, not purchased inventory.
      g.fillStyle(0xb58a5d, 1).fillRoundedRect(34, 204, 48, 42, 4).fillRoundedRect(584, 218, 34, 34, 4);
      g.lineStyle(2, 0x765235, 1).lineBetween(58, 204, 58, 246).lineBetween(601, 218, 601, 252);
    }

    // Shelf and books.
    g.fillStyle(0x5e4634, 1).fillRect(488, 52, 92, 8);
    g.fillStyle(0xa35a4a, 1).fillRect(500, 30, 10, 22);
    g.fillStyle(0x4f7a72, 1).fillRect(514, 24, 10, 28);
    g.fillStyle(0xc9a227, 1).fillRect(528, 34, 10, 18);

    // Rug pattern.
    g.lineStyle(2, 0x8a6a52, 0.45).strokeEllipse(320, 290, 300, 84);

    this.prompt?.setDepth(20);
  }

  private syncChapterUpgrades(): void {
    if (!this.chapterUpgrades) return;
    const inventory = this.bridge.current.chapterInventory ?? [];
    const inventoryKey = inventory.join('|');
    if (inventoryKey === this.chapterInventoryKey) return;
    this.chapterInventoryKey = inventoryKey;
    this.chapterUpgrades.clear();
    for (const itemId of inventory) {
      drawFirstHomeRoomUpgrade(itemId, this.chapterUpgrades);
    }
  }

  private createPet(x: number, y: number): Phaser.GameObjects.Container {
    const tail = this.add.ellipse(-20, 2, 18, 8, 0xb98453);
    const body = this.add.ellipse(0, 0, 34, 26, 0xd9a066);
    const head = this.add.circle(13, -9, 12, 0xe0ac72);
    const earLeft = this.add.triangle(6, -20, 0, 12, 6, 0, 12, 12, 0xb98453);
    const earRight = this.add.triangle(19, -20, 0, 12, 6, 0, 12, 12, 0xb98453);
    const eyeLeft = this.add.circle(9, -11, 1.8, 0x2a2118);
    const eyeRight = this.add.circle(17, -11, 1.8, 0x2a2118);
    const nose = this.add.circle(13, -6, 1.6, 0x8a5a44);
    const container = this.add.container(x, y, [
      tail,
      body,
      head,
      earLeft,
      earRight,
      eyeLeft,
      eyeRight,
      nose
    ]);
    container.setDepth(10);
    return container;
  }

  private createTasks(): TaskMarker[] {
    const definitions: Array<{ id: TaskId; x: number; y: number; labelKey: string }> = [
      { id: 'plant', x: 120, y: 292, labelKey: 'world.tasks.plant' },
      { id: 'dishes', x: 528, y: 236, labelKey: 'world.tasks.dishes' },
      { id: 'sofa', x: 346, y: 226, labelKey: 'world.tasks.sofa' }
    ];

    return definitions.map((definition) => {
      const graphics = this.add.graphics().setDepth(5);
      if (definition.id === 'plant') {
        graphics.fillStyle(0x8a5a44, 1).fillRoundedRect(108, 268, 24, 24, 4);
        graphics.fillStyle(0x2f6f4a, 1).fillCircle(120, 258, 12).fillCircle(110, 248, 8).fillCircle(130, 248, 8);
      } else if (definition.id === 'dishes') {
        graphics.fillStyle(0x9aa3a8, 1).fillRoundedRect(508, 226, 40, 12, 3);
        graphics.fillStyle(0xc9d1d5, 1).fillCircle(520, 222, 6).fillCircle(534, 224, 5);
        graphics.lineStyle(3, 0x9aa3a8, 1).lineBetween(544, 214, 544, 226);
      } else {
        graphics.fillStyle(0xc9a227, 0.85).fillRoundedRect(334, 206, 24, 16, 4);
      }
      return { ...definition, done: false, graphics };
    });
  }
}
