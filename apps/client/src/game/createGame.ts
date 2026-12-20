import Phaser from 'phaser';
import { ApartmentScene } from './ApartmentScene';
import type { Direction, GameApi, GameBridge } from './types';

/** Creates the Phaser game and exposes the small imperative API used by React. */
export function createApartmentGame(
  parent: HTMLElement,
  bridge: { current: GameBridge }
): GameApi {
  const scene = new ApartmentScene(bridge);
  // Automated browsers (Playwright) run software WebGL slowly; use the canvas renderer there
  // while real browsers keep the default AUTO (WebGL first).
  const rendererType =
    typeof navigator !== 'undefined' && navigator.webdriver ? Phaser.CANVAS : Phaser.AUTO;
  const game = new Phaser.Game({
    type: rendererType,
    parent,
    width: 640,
    height: 360,
    backgroundColor: '#1d1813',
    banner: false,
    scale: {
      mode: Phaser.Scale.FIT,
      autoCenter: Phaser.Scale.CENTER_BOTH,
      width: 640,
      height: 360
    },
    // Scope keyboard listeners to the game container: global window capture would swallow
    // spaces in text inputs and ArrowUp/ArrowDown in number inputs, and would block page
    // scrolling with arrows/Space while the game is mounted (WCAG 2.1.1).
    input: {
      keyboard: { target: parent }
    },
    scene: [scene]
  });

  if (game.canvas) {
    game.canvas.setAttribute('aria-hidden', 'true');
  }

  // Clicking/touching the scene focuses the focusable container so keyboard controls engage.
  parent.addEventListener('pointerdown', () => parent.focus());

  return {
    move: (direction: Direction) => scene.move(direction),
    interact: () => scene.interact(),
    destroy: () => game.destroy(true)
  };
}
