# Feature Specification: Our First Home / Наш первый дом

**Feature Branch**: `feature/49-first-playable-chapter-spec`

**Created**: 2026-12-22

**Status**: Owner-approved product scope; formalized specification for PM and engineering review

**Input**: GitHub Issue #49 approved body plus insider MEMBER comments 7942676357 and 7944446439. Operational claim comment 7944855026 confirms the branch and delivery scope but adds no product requirements.

## Scope and Authority

This specification formalizes the approved Feature 002 proposal exactly; it does not redesign the scenario. Issue #49 is limited to specification, UX, technical-planning, and acceptance artifacts. Production implementation belongs to #51, with identity/consent and communication/safety contracts from #50 and #52. No production code, onboarding, test-stand deployment, real participant use, or automatic implementation assignment is authorized by #49.

The approved experience is a first complete playable cooperative chapter for exactly two adults in an invitation-only isolated synthetic test world. Two participants discover independently expressed wishes, negotiate limited virtual resources, and see a tangible shared-room result. The value remains useful even if neither participant wants a romantic continuation.

The product hypothesis is intentionally unvalidated: a low-stakes cooperative goal may provide a natural conversation starter and reason to return. Game behavior is not evidence of personality, reliability, relationship quality, or romantic compatibility. Target active time is 10–15 minutes per participant across short visits, and the expected chapter duration is one or two days rather than a deadline.

## User Scenarios & Testing *(mandatory)*

### User Story 1 - Enter a shared first home (Priority: P1)

Two adults enter an invitation-only synthetic chapter and independently see the same first apartment, 1,000 virtual coins, the two participant identities and one clear next action. Each can explore the room and catalog without waiting for the other, while the system never fabricates a partner action or pressure cue.

**Why this priority**: A calm, understandable arrival establishes the shared activity before any questionnaire, profile matching or forced introductory conversation.

**Independent Test**: Two isolated browser sessions authenticated as authorized synthetic participants open the same chapter and both receive an equivalent 1,000-coin initial state; an outsider receives no chapter data and cannot subscribe to its updates.

**Acceptance Scenarios**:

1. **Given** two authorized synthetic participants in one isolated chapter, **When** both open the chapter, **Then** both see the same virtual balance, empty optional inventory, participant identities, chapter goal and independent next action.
2. **Given** only one participant has arrived, **When** that participant explores the scene or catalog, **Then** the partner is represented only as not yet ready or arrived, without a last-seen timestamp, ranking or pressure countdown.
3. **Given** an outsider, **When** that person reads, writes or subscribes to the chapter, **Then** access is forbidden.

---

### User Story 2 - Exchange private wishes through mutual reveal (Priority: P1)

Each participant privately selects up to two distinct optional catalog items, or chooses to keep the budget in reserve, and submits the list. The first list remains private until the second is submitted; both lists are then revealed atomically, with common items highlighted neutrally and without ranking either person.

**Why this priority**: Private-first, mutual reveal lets two people express preferences without accidental pressure or premature influence while creating natural conversation material.

**Independent Test**: Submit a wish list in one browser, verify that the other browser sees only a readiness state, then submit the second list and verify an identical atomic reveal in both contexts.

**Acceptance Scenarios**:

1. **Given** one participant has submitted a list and the other has not, **When** either participant reloads, **Then** no wishes are disclosed and no money is reserved or debited.
2. **Given** the partner has not submitted, **When** the first participant edits or withdraws a prior submission, **Then** the current private draft is updated and stale actions are rejected.
3. **Given** both participants have submitted, **When** the chapter reveals their lists, **Then** both sessions receive the same authored wishes, common items are highlighted neutrally, and the revealed result cannot later be changed for this chapter.
4. **Given** a participant is not ready to submit, **When** they choose not to decide yet, pause or leave the app, **Then** the draft is not treated as consent and no side effect is triggered.

---

### User Story 3 - Make and confirm a shared purchase (Priority: P1)

Either participant proposes one available item at a time. The other participant may explicitly confirm, decline, suggest another item or pause; the proposer may withdraw. Confirming the proposal deducts virtual coins once, adds one item to the shared room once, and visibly updates both sessions.

**Why this priority**: The cooperative decision loop is the core value test: limited shared resources, independent wishes and an explicit visible outcome.

**Independent Test**: A proposes the 200-coin table, B explicitly confirms, both sessions show 800 coins and one table, and repeated or concurrent confirmations cannot create a second debit or item.

**Acceptance Scenarios**:

1. **Given** no pending proposal, **When** a participant proposes quantity one of an available item, **Then** the proposal is visible with proposer, projected balance and the other participant's required next action, while the current balance is unchanged.
2. **Given** a pending proposal, **When** its proposer attempts self-confirmation, **Then** the request is refused.
3. **Given** a valid pending proposal, **When** the other participant explicitly confirms, **Then** the price is deducted exactly once, exactly one item appears in the shared room and inventory, and one shared event is emitted.
4. **Given** a pending proposal is declined or withdrawn, **When** the result is shown, **Then** it uses neutral language, costs nothing and does not affect completion eligibility, reward or a personal evaluation.
5. **Given** an unknown, unaffordable, already-owned or stale item proposal, invalid quantity or invalid price/version, **When** the action is processed, **Then** it fails safely with no negative balance or duplicated item.
6. **Given** competing proposal, confirm or withdraw commands, **When** the system serializes them, **Then** at most one pending proposal exists and every terminal action is ordered and cannot be reopened.

---

### User Story 4 - Finish the first evening, including a savings-only outcome (Priority: P1)

When both wish lists are revealed and no proposal is pending, either participant may request to finish decorating. The other participant must agree to the same current recap. The chapter then creates exactly one private keepsake of the actual room and saved balance; buying nothing and preserving all 1,000 coins is a valid completed outcome.

**Why this priority**: A mutual, low-pressure ending makes the activity feel complete even when the pair prefers to spend nothing, disagrees or wants to pause.

**Independent Test**: Both participants explicitly agree to an unchanged savings-only recap; the chapter completes once with 1,000 coins, zero purchases and a First Home keepsake.

**Acceptance Scenarios**:

1. **Given** wishes are revealed and no proposal is pending, **When** one participant requests completion, **Then** the other sees the exact recap and a fresh explicit agree-or-return-to-decisions action.
2. **Given** a finish request exists, **When** inventory, budget, proposal state or recap version changes, **Then** the previous agreement is invalidated and cannot complete the revised recap.
3. **Given** both participants agree to the same current recap, **When** completion is processed, **Then** exactly one completion record and one private keepsake are created.
4. **Given** a participant requests completion with 1,000 coins and no purchases, **When** both agree, **Then** the savings-only chapter completes normally with no reward penalty.
5. **Given** the chapter is complete, **When** either participant views the result, **Then** the room, item list and balance match authoritative state and the optional continuation feedback does not affect completion.

---

### User Story 5 - Pause, return, decline or exit safely (Priority: P2)

A participant can pause, close the browser, return later, decline a proposal, withdraw a pending action, or leave/block the synthetic chapter without forced contact or penalty. Reconnection reconstructs state from authoritative data and presents the role-appropriate next action.

**Why this priority**: Safety and consent require absence, refusal and exit to be ordinary outcomes rather than failures or punishment.

**Independent Test**: Disconnect during a proposal or finish request, reload/restart, and verify persisted state; separately exit while work is pending and verify no later write, contact, reminder or debit succeeds.

**Acceptance Scenarios**:

1. **Given** a pending proposal or finish request, **When** a browser disconnects or reloads, **Then** the chapter state and the user's role-specific action are reconstructed without duplicate side effects.
2. **Given** a participant exits or blocks before completion, **When** the exit is ordered against another concurrent command, **Then** there is one deterministic result, pending non-terminal actions are cancelled, and no later chapter write succeeds.
3. **Given** a confirmed purchase occurred before exit, **When** the chapter ends, **Then** the purchase remains historical but former-partner private drafts are no longer disclosed.

---

### User Story 6 - Use an accessible RU/EN mobile-first experience (Priority: P2)

The participant uses a cozy, visible 2D room on a 360 px portrait screen or desktop, switches between Russian and English, and completes essential actions without relying on canvas, animation, precision input or inferred status.

**Why this priority**: The pilot is Russian-first with an English baseline, and accessibility/privacy requirements apply from the first playable slice.

**Independent Test**: Complete the core flow in two independent browser contexts across RU/EN, mobile/desktop, keyboard-only navigation and reduced motion; verify an accessible text/control equivalent for the scene.

**Acceptance Scenarios**:

1. **Given** either supported locale, **When** every state from arrival through exit is shown, **Then** all visible copy is localized and no state contains hardcoded mixed-language text.
2. **Given** a keyboard-only or screen-reader user, **When** they operate the essential room, catalog, proposal and completion controls, **Then** they can complete the same flow as a pointer user.
3. **Given** reduced motion, **When** room state changes, **Then** the update remains understandable without animation.
4. **Given** reconnecting, insufficient budget, stale consent, unavailable chapter, forbidden access or a recoverable error, **When** the state is encountered, **Then** the user receives explicit localized recovery information and an authoritative refetch path.

---

### Edge Cases

- Both participants propose simultaneously: exactly one proposal may become pending; the other request fails with a stale/current-state response.
- The second participant submits wishes exactly as the first edits or withdraws: only a server-ordered current version can participate in reveal.
- A confirmation, withdrawal and exit race: no double debit, no resurrection of a terminal proposal and no post-exit chapter action.
- A finish agreement races with a new proposal or purchase: agreement to the old recap cannot complete the new state.
- The catalog contains a stale version or item price: the server rejects the stale command and offers a fresh state.
- A participant attempts quantity zero, quantity greater than one, an unavailable item or a second copy of an owned item: reject without changing balance or inventory.
- All items are unaffordable after earlier purchases: the pair may still decline, preserve the balance, finish or exit.
- A player never returns: no automatic confirmation, expiry, acceptance, punishment or invented partner response.
- A request is replayed or retried after an unknown network result: actor-scoped idempotency returns the prior result rather than issuing a second side effect.
- Private drafts must remain hidden from the partner, analytics and the narrator until mutual reveal; confirmed/revealed material only may be shown in the recap.
- Synthetic account `admin` is not an implicit spectator or gameplay override in a participant chapter.
- The application is refreshed directly at a deep chapter route: the correct authoritative state and action are restored.

## UX Specification

### Story and Initial State

Narrator copy:

- EN: “The keys are yours! You've moved into your first shared apartment. There are a few boxes, basic essentials and 1,000 game coins. What would make this place feel like home to each of you?”
- RU: «Ключи у вас! В новой квартире пока только самое необходимое и несколько коробок. У вас 1 000 игровых монет. Что поможет каждому из вас почувствовать себя здесь дома?»

The narrator never speaks for the partner and never implies real commitment, cohabitation, or romantic/sexual obligation. The initial room contains boxes and basic essentials; every purchase is optional, basic needs are met, and no player has a required item or gender-coded task.

| Item | Price | Visible result |
|---|---:|---|
| Comfortable bed / Удобная кровать | 350 | Upgrade sleeping area |
| Sofa for shared evenings / Диван | 300 | Upgrade sitting area |
| Table and kitchen set / Стол и кухня | 200 | Upgrade dining area |
| Game console / Игровая приставка | 400 | Add entertainment corner |
| Weekend trip voucher / Поездка на выходные | 450 | Pin a trip postcard to the room's memory board; no travel gameplay in this slice |
| Keep coins in reserve / Оставить в запасе | 0 | Intentional savings outcome; not an inventory item |

The 1,700-coin combined catalog exceeds the 1,000-coin starting balance, so the pair cannot buy everything. Prices and balance are approved tuning constants, not validated economy assumptions. Currency is always labelled virtual.

### Required Screen and Wireframe Flow

1. **Arrival / move in** — Header: chapter title, shared virtual balance, both avatars, step/status, leave/pause. Main scene: cozy room and boxes. One primary action: “Choose what matters to you / Выбрать, что мне важно”. Show whether the partner has arrived, never last-seen or online-pressure status.
2. **Private wish list** — Keep the room visible while presenting compact catalog cards. Permit up to two distinct choices or the mutually exclusive reserve choice. Show previews, virtual prices, optional neutral reasons, explicit submit, and a separate not-ready/pause path. Internal synthetic testing may use a note of at most 240 characters; external free text is disabled pending #52.
3. **Reveal** — Show both authored lists atomically, highlight overlap gently, and use the prompt: “What shall we add first? You can choose something different from your wish list or keep the coins.” Neither a match warning nor a good/bad judgment is shown.
4. **Waiting / alternative** — EN: “Your wishes are ready. When your partner is ready, you'll see both lists. You can close the app and return later.” RU: «Твои пожелания готовы. Когда второй участник закончит выбор, вы увидите оба списка. Можно закрыть приложение и вернуться позже.» Show only “Partner is choosing” or “Partner is ready” before mutual reveal.
5. **Pending decision** — Show combined wishes, virtual balance, affordable previews, the one pending proposal, explicit proposer and next actor, projected balance, and only role-appropriate approve, decline, withdraw, or suggest-another actions. Use a small shared decision timeline, not a global feed.
6. **Completion** — Show actual room before/after, agreed items, saved coins, private First Home keepsake, narrator ending, optional private feedback, and clear exit. A no-purchase completion displays the deliberate 1,000-coin reserve outcome.
7. **Exit and recovery** — Provide explicit leave, block, loading, offline/reconnecting, stale decision, insufficient budget, unavailable chapter, forbidden, and recoverable-error states. Preserve only safe local drafts and refetch before a fresh explicit action.

The portrait-first layout stays centered on the visible 2D room. Desktop remains responsive. Essential controls and room results require text equivalents, keyboard operation, screen-reader labels, visible focus, sufficient contrast, and a reduced-motion alternative.

### Language and Interaction Boundaries

Neutral structured wish reasons are: “Comfort / Комфорт”, “Fun together / Вместе веселее”, “Practical / Практично”, “I like it / Мне нравится”, and “Save for later / На будущее”. Reasons may be omitted. Use “The proposal was declined / Предложение отклонено”, not blame, disappointment, urgency, gender, sexuality, or punishment language. Optional feedback choices are “I'd play another chapter / Хочу ещё главу”, “Not now / Пока нет”, and “Skip / Пропустить”.

## Requirements *(mandatory)*

### Functional Requirements

- **FR-001**: The chapter MUST be isolated to exactly two authorized adult synthetic participants for the approved test world and MUST reject outsider reads, writes and live subscriptions.
- **FR-002**: The chapter MUST begin with 1,000 integer virtual coins, zero chapter purchases, the minimal apartment, the approved catalog snapshot and no inferred real-world commitment.
- **FR-003**: The catalog MUST offer bed (350), sofa (300), table/kitchen set (200), console (400), weekend-trip voucher (450) and a mutually exclusive reserve option (0), with at most one purchased copy of each item per chapter.
- **FR-004**: Every participant MUST be able to explore the room and public catalog independently before the partner arrives or acts.
- **FR-005**: Each participant MUST be able to create a private draft of up to two distinct wishes or reserve the budget; advancing the beat requires at least one explicit choice, while “not sure yet” leaves the draft unsubmitted.
- **FR-006**: Optional wish reasons MUST be limited to Comfort, Fun together, Practical, I like it or Save for later; internal synthetic testing MAY use a 240-character note, but external free text is disabled until separately approved safety work.
- **FR-007**: The system MUST keep submitted wishes private until both participants submit and MUST then reveal both authored lists atomically and highlight overlap without judgment or ranking.
- **FR-008**: Wishes MUST NOT debit, reserve inventory, reserve money or become purchase orders; the mutual reveal MUST be immutable for that chapter.
- **FR-009**: Exactly one pending shared proposal MUST be allowed at a time, containing one item at quantity one, and the proposer MUST NOT be able to self-confirm.
- **FR-010**: A proposal MUST show the authoritative current balance, projected balance, proposer and whose explicit action is next; silence, time, a wish or an agent response MUST never count as confirmation.
- **FR-011**: The partner MUST be able to confirm or decline a proposal; both the partner and proposer MUST be able to choose the other role-appropriate resolution actions defined by the UX, including withdrawal or suggesting an alternative.
- **FR-012**: A successful confirmation MUST revalidate chapter, membership, active consent, item uniqueness, catalog version/price and current balance, then atomically debit once, add exactly one item and emit one shared event.
- **FR-013**: Replay, duplicate, concurrent and stale commands MUST NOT double-charge, duplicate inventory, reopen a terminal proposal or create a negative balance.
- **FR-014**: Proposal decline, withdrawal and alternative suggestion MUST have no monetary cost, XP penalty, blame language or effect on completion eligibility.
- **FR-015**: A confirmed purchase MUST produce a visible room update in both sessions; reconnect or reload MUST reconstruct the update from authoritative state rather than local animation.
- **FR-016**: A participant MUST be able to request completion only after mutual wish reveal and with no pending proposal; the request MUST NOT debit or reserve anything.
- **FR-017**: Completion MUST require two explicit agreements to the same current recap/version and MUST invalidate prior consent after any budget, inventory or proposal-state change.
- **FR-018**: A completed chapter MUST create exactly one private First Home keepsake and MUST permit savings-only completion with zero purchases and 1,000 remaining coins.
- **FR-019**: Optional post-completion continuation feedback MUST be private and non-blocking, accept “another chapter”, “not now” or “skip”, and MUST NOT disclose one person's answer to the other.
- **FR-020**: The product MUST provide a visible home and keepsake as the immediate reward; it MUST NOT add a compatibility score, psychological label, leaderboard, attractiveness rating or purchase/spending/pace-based advantage.
- **FR-021**: Exit or block MUST terminate further chapter contact and writes for both participants, cancel pending proposal/finish actions without debit, and retain only authorized historical material according to separately approved retention policy.
- **FR-022**: The system MUST preserve chapter state independently of browser session and locale and MUST order concurrent commands authoritatively.
- **FR-023**: Pause MUST be participant-local and MUST NOT automatically defeat, expire, accept, purchase, finish or notify after exit/block.
- **FR-024**: The UX MUST provide mobile portrait and desktop layouts focused on the visible room, with one clear current action and no large administrative table or global feed.
- **FR-025**: Every state and action MUST be available in RU/EN with localized copy, labels and errors; essential controls MUST remain operable without canvas, motion, pointer precision or photos.
- **FR-026**: The UX MUST provide explicit loading, offline/reconnecting, insufficient-budget, stale-decision, unavailable-chapter, forbidden, recoverable-error and exit states without hiding failed side effects or silently changing idempotency keys.
- **FR-027**: The experience MUST use neutral wording, no gender-coded tasks, no sexualized content, no urgency countdown, no penalty for absence or refusal, and no forced sharing of contact details.
- **FR-028**: Product analytics MUST be excluded from this slice unless separately approved; any later event proposal MUST avoid free text, real identities, private wishes, exact presence timestamps, message content and person-level scoring.
- **FR-029**: No real participant onboarding, real user data, real payment, unapproved free-text collection, synthetic partner automation or public sharing of keepsakes MUST occur in this slice.

### Authoritative State and Technical-Planning Constraints

- Chapter lifecycle: ARRIVAL → WISHES → DECISIONS → COMPLETED; terminal ENDED occurs when either participant leaves or blocks before completion. ARRIVAL is presentation, not a global presence lock. WISHES advances only after both submissions. DECISIONS contains no-pending, pending-proposal, and finish-request substates.
- PAUSE is a participant-level preference or absence, not an automatic defeat or forced state transition. Browser session and locale do not own durable chapter state.
- Proposal lifecycle: PENDING → CONFIRMED, DECLINED, WITHDRAWN, or CANCELLED on terminal chapter. No transition exists out of a terminal proposal status. Closing the browser does not cancel valid pending work.
- Ordinary gameplay requires server-side membership and active-consent checks on every read, write, and live subscription. No ordinary implicit admin override or public synthetic admin spectator is allowed.
- State-changing transitions require actor/command/fingerprint idempotency, versioned snapshots, and ordered concurrency handling. Purchase, inventory, proposal closure, and shared event must be consistent as one authoritative result. A stale UI refetches and requests fresh explicit consent.
- Reconnect reconstructs authoritative chapter, proposal, and finish state. Animation and local draft storage cannot become alternate sources of truth, and a retry must not receive a new idempotency identity for the same intended side effect.
- #51 reuses the existing foundation purchase concept. It must not create a multi-item payment, a new general economy, or an independent balance authority.
- Exit/block cancels pending proposal and finish work, prevents later contact, writes, or notifications, and protects private drafts. Confirmed historical purchases remain, subject to the retention/deletion policy owned by #52.

### Observation Without Inference

| Interaction | Observable fact | Interpretation boundary |
|---|---|---|
| Wish submission | Both expressed an option | Not a personality type or honesty score |
| Proposal and response | A proposal was made, accepted, or declined | No ranking for initiative or spending |
| Alternative suggestion | A different option was offered | Not proof of flexibility or relationship competence |
| Mutual purchase or finish | Both agreed to a shared result | Not evidence of real-world romantic compatibility |
| Pause or exit | Participation was interrupted or ended | No negative inference about reliability |

The chapter performs no behavioral-profile computation, matching adjustment, sensitive-trait inference, or public rating. For #54, the proposed minimal event names are `chapter_started`, `wishes_revealed`, `proposal_resolved`, `chapter_completed`, `chapter_ended`, and optional private return/feedback facts. The core proposed measure is the proportion of pairs with both participants starting that reach a mutual outcome, including savings-only completion, reported with denominator, abandonment, and return separately. This feature does not approve collection.

### Data, Privacy, and Retention Boundaries

- Test data is synthetic and isolated. Real identities, real participant data, production credentials, public onboarding, and public user testing are prohibited in this scope.
- Private wishes remain hidden before mutual reveal and are unavailable to the former partner after exit/block. They are not analytics payloads, keepsake content, or public sharing material.
- The keepsake is private to authorized participants and subject to the retention/deletion design owned by #52. No personal-note screenshot or public share URL is implied.
- Detailed retention durations, deletion workflow, real-person moderation, legal residency, and external-testing policy are explicit dependencies, not guessed values.
- Optional return feedback is a specified placeholder/mock flow until #54 approval; it does not collect or disclose unapproved personal data.

### Key Entities *(include if feature involves data)*

- **Chapter**: One isolated first-home experience linking exactly two authorized participants to a lifecycle state, catalog snapshot, balance and authoritative version.
- **Participant Membership**: A participant's authorization and active-consent relationship to one chapter; it gates every read, command and live subscription.
- **Wish List**: A private set of one or two distinct wishes or reserve intent, optional neutral reasons and submission/reveal version.
- **Catalog Item**: Versioned optional item with localized name/description, virtual price, uniqueness rule and visible room result.
- **Purchase Proposal**: One explicit item request with proposer, recipient, fingerprint, pending/terminal state and idempotency scope.
- **Purchase**: One confirmed, atomic chapter debit and inventory addition tied to a terminal confirmed proposal.
- **Inventory Item**: The purchased catalog result currently represented in the room and recap.
- **Finish Request**: A participant's request to complete one exact recap/state version, with first agreement and second agreement/withdrawal state.
- **Keepsake**: One private completed-room summary and thumbnail created after two matching finish agreements.
- **Chapter Event**: A deduplicated, ordered fact for durable reconstruction and participant-visible timeline.

## Success Criteria *(mandatory)*

### Measurable Outcomes

- **SC-001**: The approved UX can be evaluated end to end across the seven specified views in a target of 10–15 active minutes per participant, without using that target as a deadline, penalty, or validated engagement claim.
- **SC-002**: A future #51 implementation demonstrates the entire P1 cooperative loop for two independent synthetic participants, including private wish reveal, explicit proposal resolution, visible room change, and mutual finish.
- **SC-003**: A pair can reach a valid completed outcome by spending or by deliberately saving all 1,000 virtual coins; savings-only completion receives the same completion and keepsake eligibility.
- **SC-004**: Every state-changing path in AC-01 through AC-09 preserves explicit consent and authoritative consistency with no duplicated side effect, negative balance, unauthorized access, or post-exit action.
- **SC-005**: AC-10 can be exercised at 360 px portrait and desktop in RU/EN with direct navigation/reload, keyboard-only use, a screen-reader equivalent, explicit error states, and reduced motion.
- **SC-006**: AC-11 and AC-12 can verify that the slice contains no person/compatibility score, unapproved telemetry or free text, real onboarding, fake partner response, production credential, or shared-fixture corruption.
- **SC-007**: Every functional requirement FR-001 through FR-029 is traceable to AC-01 through AC-12 or an explicit planning-only scope boundary, and every acceptance criterion remains unmodified from the approved Issue #49 text.
- **SC-008**: Any later product measure reports the proportion of pairs with both participants starting that reach a mutual outcome, including savings-only completion, with denominator, abandonment, and return separate; no validated relationship claim is made.
- **SC-009**: #49 contains specification, UX, technical-planning, and acceptance artifacts only; no production implementation or deployment evidence is claimed as complete by this feature.

## Binding Implementation Acceptance Scenarios

The following AC-01 through AC-12 text is preserved from the owner-approved Issue #49 body. These criteria are binding after specification approval and are exercised under #51; none is executed or weakened by this #49 specification task.

| ID | Given / When / Then |
|---|---|
| AC-01 | Two authorized synthetic participants start an isolated chapter → both see the same 1,000 coins and empty optional inventory, separate private wish drafts; outsider cannot read/write/subscribe. |
| AC-02 | One submits while the other is absent → no disclosure of wishes, no debit, safe pause/reload. When both submit → atomic reveal with correct authors, same state in independent browsers. |
| AC-03 | A proposes table for 200 → 1,000 unchanged; A cannot self-confirm; B explicitly confirms → 800 and exactly one table, visible in both sessions; repeated/concurrent confirmation cannot charge again. |
| AC-04 | B proposes console (400), A declines, B proposes sofa (300), A confirms → 500 and table+sofa; refusal leaves budget and reward unaffected. Withdrawal vs confirmation races are safe. |
| AC-05 | Select an unaffordable, unknown, already bought item or invalid quantity/price/version; simultaneously propose from both browsers → fail safely, no negative balance/duplicate items, at most one pending proposal. |
| AC-06 | Both decide to keep all coins and explicitly finish the same recap → completed with 1,000, no purchases, keepsake; different spending preferences or savings do not change game completion eligibility. |
| AC-07 | One requests finish, then a state-changing action or return to decisions happens → old consent cannot finish revised recap; only two explicit current-version agreements finish once. |
| AC-08 | Disconnect/reload/restart mid-proposal or finish request → correct persisted state and role-specific next action; no duplicated side effect; late/offline partner is not penalized. |
| AC-09 | Either participant exits/blocks while a proposal/finish request is pending → terminal state, pending canceled, no later write/contact/notification. Race with confirm yields one consistent ordered result. |
| AC-10 | Verify two independent browser contexts on mobile/desktop in RU/EN, direct navigation/reload, keyboard-only and screen-reader equivalent, error states, reduced motion; the actual room visibly changes on confirmation and recap matches authoritative state. |
| AC-11 | No chat volume, spending, speed or selection feeds a person/compatibility score. No unapproved telemetry or free-text capture, no real user onboarding, no fake partner response. |
| AC-12 | Test fixtures are isolated and repeatable; documented deterministic reset for authorized synthetic test operator; no corruption of a shared demo or use of production credentials. |

### Requirement-to-Acceptance Mapping

| Product criterion | Binding specification requirements | Delivery owner |
|---|---|---|
| AC-01 | FR-001, FR-002, FR-003, FR-004, FR-005, FR-022 | #51, with membership contract from #50 |
| AC-02 | FR-005, FR-006, FR-007, FR-008, FR-022, FR-026 | #51 |
| AC-03 | FR-009, FR-010, FR-012, FR-013, FR-015 | #51 |
| AC-04 | FR-011, FR-014, FR-015 | #51 |
| AC-05 | FR-003, FR-009, FR-012, FR-013, FR-022 | #51 |
| AC-06 | FR-016, FR-018, FR-019, FR-020 | #51 |
| AC-07 | FR-016, FR-017, FR-022 | #51 |
| AC-08 | FR-015, FR-022, FR-026 | #51 |
| AC-09 | FR-021, FR-023 | #51 with terminal/safety contract from #52 |
| AC-10 | FR-024, FR-025, FR-026, FR-027 | #51 |
| AC-11 | FR-020, FR-027, FR-028, FR-029 | #51/#52/#54 boundaries |
| AC-12 | FR-001, FR-022, FR-029 | #51 plus authorized synthetic-stand operator process |

#51 validation must include domain and integration invariant tests, authorization and contract tests, UI tests, and two-context browser tests on an isolated synthetic stack. Unrun limitations are reported NOT VERIFIED. Exact staged-tree independent engineering acceptance and required green CI precede implementation handoff; #49 itself performs no runtime acceptance execution.

## Dependencies and Delivery Split

- **#49**: Formal specification, UX, technical-planning constraints, requirement mapping, and acceptance strategy only. No production implementation or automatic agent assignment.
- **#50**: Durable invited identity, pair membership, and mutual consent. #51 may use a synthetic pair fixture after contracts are agreed; isolated prototyping need not wait for real onboarding.
- **#51**: Chapter mechanics, deterministic content, authoritative state/commands, and UI. It exercises AC-01 through AC-12 and reuses existing purchase rules without another balance authority.
- **#52**: Contextual free text, safety, exit/block/report/moderation, and retention/deletion. Minimum terminal/authorization behavior is designed together with #51; external participants require complete safeguards.
- **#53**: Later progression, opt-in reminders, and Life Agent behavior. This chapter has no reminder, countdown, or late penalty.
- **#54**: Private feedback and measurement with privacy/retention review. This chapter specifies placeholder feedback but does not collect it.
- **#46**: Test-stand security blocks external testing, not local synthetic development. #1 remains a separate final live-acceptance dependency; #47/#48 maintenance may proceed separately after approval.

## Out of Scope

Full Sims-like simulation, 3D, real-world dating/matching, public profiles/photos, pet simulation, personal energy/time economy, public multiplayer spaces, real-money economy, arbitrary AI-generated scenarios, psychological scoring, deep compatibility/dealbreaker questionnaires, public leaderboards, open registration, native-store release, production deployment, and all other implementation work assigned to #50–#54.

## Assumptions

- This feature documents and plans the approved Feature 002 product behavior; it does not authorize production code implementation or deployment within Issue #49.
- Insider comment 7942676357 establishes the dependency order and scope split; owner approval comment 7944446439 applies to #49 only and does not make #50–#54 Ready.
- Runtime implementation is owned by #51, using synthetic pair fixtures until invited identity (#50) and safety/exit contracts (#52) are ready.
- RU/EN, a 360 px portrait layout, keyboard and screen-reader operation, visible focus and reduced motion are required from the first implementation slice.
- Prices and the 1,000-coin balance are tuning constants for the synthetic chapter, not validated economy assumptions. Basic needs are met; saving all coins is a valid outcome.
- No second chapter starts automatically; progression, reminders, and feedback measurement are deferred to #53/#54.
- No real pilot, external invitation, real data, profile/photo, public keepsake, chat, or payment exists in this feature.
- Detailed retention, external moderation, real-person data residency, and reminder behavior remain resolved only in the separately approved dependent work; #49 records the boundary instead of guessing values.
