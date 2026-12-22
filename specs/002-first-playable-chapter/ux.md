# UX Design: Our First Home

## Scope

Mobile-first synthetic demo for two existing participants. The visible flow begins from existing synthetic login; external onboarding, real invitations, chat, public profile, public keepsake and block/report outcomes remain out of scope. #50 supplies membership/fixture state; #51 supplies chapter behavior.

## Persistent shell

1. Header: DuoVita, synthetic-demo marker, RU/EN, theme.
2. Chapter title and Safety control (`Pause`, `Leave chapter`; block/report reserved as disabled/future surfaces until #52).
3. Connection/reconnecting state and Refresh.
4. 16:9 room, shared virtual balance, inventory and two participant identities.
5. One current action panel.
6. Catalog/history/recap/recovery as supporting detail, never a global feed.

No online-status pressure, exact last-seen, countdown, leaderboard, score or inferred emotion.

## Mobile wireframes

### 0. Synthetic pair entry

A fixture banner and the ordinary Alice/Bob login. If an internal invitation is used, show: invitation for the test chapter, expiry, adult/privacy checkboxes and locale; copy once into the other synthetic session. Real contact details, passwords and public links are absent.

### 1. Arrival — 360 px

- Header and Safety remain visible.
- Room preview.
- `1,000 virtual DV`.
- You/partner display names and readiness.
- Goal: “Make a shared home at your own pace.”
- Primary: `Choose wishes`.
- Secondary: `Explore room`, `View catalog`.

### 2. Private wishes

- Title: `What would you like in your home?`
- Privacy copy: hidden until both submit.
- Six large cards: bed, sofa, table/kitchen, console, weekend trip, reserve.
- Up to two distinct item wishes OR reserve, never both.
- Optional reason chips only; no external free-text field.
- Primary: `Submit privately`; secondary `Not sure yet`, `Pause`.
- Selecting or editing is visibly “draft”, not consent.

### 3. Waiting / reveal

After submit: receipt, partner-ready status and edit/withdraw while reveal has not occurred. No partner wish content enters the DOM, accessibility tree, logs or analytics.

After both submit: equal `Your wishes` / `Partner's wishes` cards, textual `In common` badge, immutable privacy notice. Primary: `Choose an item to propose`.

### 4. Proposal

One card shows item, quantity one, proposer, current/projected balance and “No money has been spent.”

Recipient: `Confirm purchase`, `Decline`, `Suggest another item`. Proposer: `Withdraw proposal`, `Pause`; never self-confirm. Suggest-another resolves the current proposal neutrally, then opens the catalog.

Confirmation updates room, inventory and history only after authoritative state. Decline/withdraw is neutral and has no cost or evaluation.

### 5. Finish / recap

Available after reveal and no pending proposal. Show room, purchased items or `No purchases`, remaining balance and agreement state.

- First actor: `Request to finish` / `Return to decisions`.
- Second actor: `Agree to finish` / `Return to decisions`.
- State change: `The recap changed. Review the current result before agreeing.`

### 6. Completion / exit

Completion screen: First Home, room/keepsake, inventory, saved balance and “A fully saved budget is a completed home.” Optional local/private choices: another chapter, not now, skip; never reveal the other answer or auto-start a chapter.

Pause is client-local. Leave is a terminal confirmation: pending actions are cancelled, no later contact/write, confirmed history remains subject to approved retention. Block/report controls are not implemented until #52.

## Responsive behavior

- 360/390 px: one column, 16 px outer spacing, 44 px targets, room first, current action next.
- 768 px: two columns only when each is at least 320 px.
- 1280/1440 px: room plus action panel; never spread one decision across the full width.
- Respect `safe-area-inset-*`; landscape keeps room and moves controls horizontally without shrinking targets.
- Long RU copy wraps; no fixed-width labels or page-level horizontal scrolling.

## Accessibility

- Essential room contents/actions have a semantic list/button equivalent; Phaser is not the sole path.
- Focus order: header/safety -> shared context/room alternative -> current action -> support.
- Move focus to the stage heading after reveal/resolution/finish/completion.
- Reduced motion removes pet animation, pulsing state and balance/transition animation.
- Readiness, overlap, success and error use text/icon, not color alone.
- WCAG AA, visible focus, zoom/reflow, keyboard-only operation and i18next/ICU parity.

## Reconnect and error UX

- Reconnecting: last authoritative view read-only plus Refresh.
- Unknown mutation result: “Checking the result…” then authoritative refetch; never blindly repeat.
- Stale proposal/recap: invalidate controls, explain change, require fresh explicit action.
- Insufficient budget: show current/projected balance and alternatives; no blame.
- Forbidden/unavailable: do not leak names, wishes, room or catalog details.
- Scene failure: description/list path remains fully usable.
- Direct deep-link reload restores the server stage, not a local animation.

## RU/EN copy inventory

| Purpose | RU | EN |
|---|---|---|
| Title | Наш первый дом | Our First Home |
| Goal | Обустройте общий дом в своём темпе. | Make a shared home at your own pace. |
| Privacy | Ваши пожелания останутся личными, пока оба участника не отправят их. | Your wishes stay private until both participants submit. |
| Submit | Отправить конфиденциально | Submit privately |
| Waiting | Ждём, когда партнёр отправит пожелания. | Waiting for your partner to submit. |
| Reveal | Ваши пожелания теперь открыты друг другу. | Your wishes have now been revealed to each other. |
| Common | Совпало у обоих | In common |
| Confirm | Подтвердить покупку | Confirm purchase |
| Decline | Отказаться без изменений | Decline with no changes |
| Alternative | Предложить другой предмет | Suggest another item |
| Decline reassurance | Отказ ничего не меняет и не влечёт последствий. | Declining changes nothing and has no penalty. |
| Request finish | Предложить завершить | Request to finish |
| Agree finish | Согласиться на завершение | Agree to finish |
| Stale recap | Состав дома изменился. Проверьте актуальный итог перед согласием. | The recap changed. Review the current result before agreeing. |
| Savings | Весь бюджет сохранён — это тоже завершённый дом. | The full budget is preserved—this is also a completed home. |
| Pause | Поставить на паузу | Pause |
| Leave | Покинуть главу | Leave chapter |

## Review findings

- A fixture sign-in must never be presented as public onboarding or proof of membership.
- Private wishes must never enter live events, DOM, logs or analytics before reveal.
- “Connected” must not mean partner presence.
- Unknown-result retries must preserve one idempotency key and refetch before enabling another action.
- Existing quantity/note purchase UI is chapter-incompatible and requires a dedicated chapter flow.
- Savings-only completion must look complete, not empty or unsuccessful.
