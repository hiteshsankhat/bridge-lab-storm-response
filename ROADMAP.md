# Bridge Lab Storm Response roadmap

Follow the milestones in order. Each checkbox is a task you can complete and check off on its own. Finish each sub-milestone when its tasks are complete, then run the milestone check before moving on. The [README](README.md) describes the game design and the target stack.

| Milestone | Deliverable |
| --- | --- |
| [1. Playable slice](#1-playable-slice) | A complete Clinic Crossing mission with two routes, fraction challenges, and local resume |
| [2. Alpha](#2-alpha) | A three-mission campaign, adaptive practice, replay, and a mission editor |
| [3. Portfolio v1](#3-portfolio-v1) | Classroom assignments and reporting, polished content, and desktop releases |

## 1. Playable slice

### 1.1 Define Clinic Crossing

Use the following starter values for the first playable board. The cart repair cost and extra half-metre of timber are proposed prototype values.

| Starting condition | Value |
| --- | --- |
| Depot stock | Two crates, two `¾ m` timber sections, and one `½ m` timber section |
| Clinic stock | Zero crates |
| Footbridge | Blocked at start, costs `1½ m` of timber to repair, carries one crate per trip |
| Cart crossing | Blocked at start, costs `2 m` of timber to repair, carries two crates per trip |
| Required objective | The clinic receives two crates |

- [ ] Sketch a grid with the depot, clinic, and two alternative crossings.
- [ ] Give each site, route, repair job, and objective a stable ID.
- [ ] Write the mission briefing around the clinic's two-crate request.
- [ ] Write the expected state after each step of the footbridge route.
- [ ] Write the expected state after each step of the cart route.

### 1.2 Implement the mission rules in the C# core

#### Map and inventory

- [ ] Represent a site and its grid position.
- [ ] Represent a route with endpoints, cells, capacity, and open or blocked status.
- [ ] Add a route query that finds an open path between two sites for a given cargo size.
- [ ] Represent timber quantities as exact numerator and denominator pairs with a unit.
- [ ] Add the depot and clinic inventories to the mission state.
- [ ] Define the initial mission state from the Clinic Crossing starting conditions.

#### Repairs, deliveries, and objectives

- [ ] Define each repair job's target route and timber requirement.
- [ ] Check that a repair targets a crossing that is still blocked.
- [ ] Check that the required timber is available before a repair can commit.
- [ ] Commit the timber deduction and route opening in one state update.
- [ ] Check that a delivery has an open route to its destination.
- [ ] Check the requested crate count against the route's per-trip capacity.
- [ ] Check the requested crate count against the depot's remaining stock.
- [ ] Commit the crate transfer in one state update.
- [ ] Complete the mission when the clinic receives its second crate.
- [ ] Verify that delivery over a blocked route leaves the state intact.
- [ ] Verify that a two-crate delivery is rejected on the footbridge.
- [ ] Verify that a repair with insufficient timber leaves the stock and crossing intact.
- [ ] Verify that repeating an already committed repair spends timber only once.

### 1.3 Add job-linked fraction questions

- [ ] Author the footbridge question asking for the total of two `¾ m` sections.
- [ ] Write targeted feedback for the `6/8 m` answer choice.
- [ ] Write a number-line hint that shows two jumps of `¾ m`.
- [ ] Author a cart question that checks whether `8/4 m` meets the `2 m` repair requirement.
- [ ] Open the appropriate question when a player starts a repair job.
- [ ] Record each submitted choice against the active job run.
- [ ] Record hint use against the active job run.
- [ ] Keep the question open for another attempt after a wrong answer.
- [ ] Make a correct answer unlock confirmation for that repair job.
- [ ] Recheck the active job and its current cost when the player confirms the repair.
- [ ] Record an independent outcome for a first-try correct answer without a hint.
- [ ] Record a supported outcome for success after a hint or wrong answer.
- [ ] Keep an unsolved job's outcome incomplete.
- [ ] Verify that a wrong answer leaves the timber stock and crossing status intact.
- [ ] Verify that a solved question leaves the crossing blocked until confirmation.

### 1.4 Build the learner screens in Godot

#### Briefing and mission board

- [ ] Create the briefing screen with a button that opens Clinic Crossing.
- [ ] Render the grid, sites, and routes on the mission board.
- [ ] Add a distinct label or icon for each route's open or blocked status.
- [ ] Display the depot's current stock.
- [ ] Display the clinic's progress toward two crates.
- [ ] Show a selected repair's timber cost and the route's capacity.
- [ ] Connect the repair button to the core's start-job command.
- [ ] Connect the delivery controls to the core's delivery command.
- [ ] Display the reason when a delivery or repair is rejected.

#### Challenge panel and input

- [ ] Display the active question and its answer choices.
- [ ] Show the feedback associated with the submitted answer.
- [ ] Render the footbridge number line on request.
- [ ] Show the written hint alongside the number line.
- [ ] Expose **Confirm Repair** after the question is solved.
- [ ] Add a way to cancel the job and return to the board.
- [ ] Add directional keyboard navigation on the board.
- [ ] Map Enter to the focused confirmation or answer action.
- [ ] Map Esc to the relevant back or cancel action.

### 1.5 Save, resume, and debrief

- [ ] Assign an attempt ID when a new mission starts.
- [ ] Store the attempt's mission version, rules version, and seed.
- [ ] Write the mission snapshot to local SQLite after each accepted command.
- [ ] Include the active job, challenge, answer history, and hint state in the saved snapshot.
- [ ] Refresh the board after the local write succeeds.
- [ ] Restore the newest in-progress attempt from a **Resume** action.
- [ ] Start a fresh attempt when the player chooses **Restart**.
- [ ] Retain the previous attempt for history.
- [ ] Show committed repairs and delivery totals in the debrief.
- [ ] Show each job's learning outcome in the debrief.
- [ ] Add a **Replay Mission** action that starts from the original mission state.
- [ ] Verify that a process relaunch during a question restores the same question and support history.
- [ ] Verify that a process relaunch after repair restores the open crossing and the deducted stock.

**Milestone check**

- [ ] Complete the footbridge route in two trips and confirm `½ m` of timber remains.
- [ ] Complete the cart route in one trip and confirm `0 m` of timber remains.
- [ ] Run a wrong answer, visual hint, correct retry, repair confirmation, and delivery in one playthrough.

## 2. Alpha

### 2.1 Load and validate versioned mission packs

- [ ] Define the JSON pack format with pack ID, pack version, and schema version.
- [ ] Move the Clinic Crossing map, starter inventory, and objectives into a pack.
- [ ] Move the repair jobs and their challenge links into the same pack.
- [ ] Load the JSON pack through `System.Text.Json` at the mission entry point.
- [ ] Reject unsupported schema versions with a clear error.
- [ ] Check for duplicate stable IDs within the appropriate scope.
- [ ] Check that referenced sites, routes, jobs, skills, and challenges exist.
- [ ] Check that site positions and route cells are within the grid.
- [ ] Check answer specifications and their units.
- [ ] Check that referenced assets exist.
- [ ] Check for cycles in prerequisite links.
- [ ] Check that each required objective has a reachable prerequisite chain.
- [ ] Add a scenario fixture that proves the footbridge route is achievable with the published stock.
- [ ] Add a scenario fixture that proves the cart route is achievable with the published stock.
- [ ] Add an invalid fixture with a required objective that the available stock makes unreachable.
- [ ] Make validation fail when a required objective's scenario cannot finish under the published route and stock rules.
- [ ] Run structural checks and scenario fixtures from a headless validator.
- [ ] Resolve saved attempts against their original pack version after a content update.

### 2.2 Extend assessment and adaptive practice

#### Exact answers and authored support

- [ ] Define the five campaign skills and their prerequisite links.
- [ ] Add numerator and denominator fields to the challenge panel.
- [ ] Give a clear input error for a zero denominator.
- [ ] Compare equivalent fractions using exact arithmetic.
- [ ] Associate authored misconception tags with relevant distractors.
- [ ] Group equivalent retry questions by their authored variant group.
- [ ] Add a measurement-strip visual model for lengths and remaining quantities.
- [ ] Add a ratio-table visual model for rates and scale factors.

#### Prerequisite practice and scoring

- [ ] Count wrong submissions on the main question for the current job run.
- [ ] Offer one suitable prerequisite question after two incorrect main-question submissions, when available.
- [ ] Return the learner to the job's original skill after the prerequisite activity.
- [ ] Select an equivalent retry variant when one is available.
- [ ] Keep all retries and prerequisite practice tied to the original job-run ID.
- [ ] Preserve one outcome for the job when the learner completes prerequisite practice and then solves it.
- [ ] Verify the retry flow for a challenge without an eligible prerequisite question.
- [ ] Verify that mathematically equivalent exact answers receive the same result.

### 2.3 Log commands and reproduce attempts

- [ ] Record accepted commands with the attempt ID and command sequence.
- [ ] Write the accepted command and its latest snapshot in one SQLite transaction.
- [ ] Give learning events a sequence independent of command order.
- [ ] Make challenge choice reproducible from the attempt seed and stable candidate order.
- [ ] Keep timestamps and animation state out of rule decisions.
- [ ] Build a headless replay runner that opens the pinned pack and rules versions.
- [ ] Apply the command log in sequence starting from the recorded initial state or snapshot.
- [ ] Compare replay checkpoints with the recorded logical state.
- [ ] Verify replay of a run that includes a wrong answer, prerequisite practice, and recovery.

### 2.4 Expand the campaign

#### Keep the Lights On

- [ ] Draw a map with two sites needing power and a shared fuel supply.
- [ ] Specify each site's fuel consumption rate and runtime requirement.
- [ ] Implement the power allocation job with exact fuel costs.
- [ ] Author a fraction-subtraction question about remaining fuel.
- [ ] Author a unit-rate question about fuel consumption.
- [ ] Record a successful scenario that reaches the required power objectives.

#### Island Supply Run

- [ ] Draw a map with shelters, supply routes, and different carrying limits.
- [ ] Specify the ratio for each shelter's supply kit.
- [ ] Implement kit assembly using scaled quantities from the depot stock.
- [ ] Author a ratio-scaling question for a shelter order.
- [ ] Author a rate comparison for two delivery plans.
- [ ] Add an optional objective that rewards preserving supplies or choosing a suitable route.
- [ ] Record a successful scenario that reaches all required shelter objectives.

#### Mission selection and progress

- [ ] List all three missions on the mission-selection screen.
- [ ] Unlock the next mission when the current mission's required objectives are met.
- [ ] Show completed attempts in local history.
- [ ] Show independent and supported results by skill in local history.
- [ ] Explain which required objective has become unreachable when the player reaches a dead end.
- [ ] Offer a restart from the dead-end screen.

### 2.5 Build the mission editor

#### Draft editing

- [ ] Open a new or existing mission as a draft.
- [ ] Add a tool to paint grid tiles.
- [ ] Add a tool to place and move sites.
- [ ] Add a tool to connect sites with routes.
- [ ] Add fields for route capacity and initial status.
- [ ] Add fields for job targets, prerequisites, costs, and effects.
- [ ] Add fields for required and optional objectives.
- [ ] Add fields for challenge answers, visual models, and feedback.
- [ ] Save the editable draft locally.

#### Validate, test-play, and export

- [ ] Run the shared pack validator on the current draft.
- [ ] Show validation errors next to the relevant content where possible.
- [ ] Launch the normal gameplay scene with a temporary copy of the draft.
- [ ] Store editor playtests under their own attempt IDs.
- [ ] Return from a playtest to the same draft.
- [ ] Export a valid draft as a new immutable pack version.
- [ ] Open the exported pack from the game.

**Milestone check**

- [ ] Finish all three missions from the mission-selection screen.
- [ ] Create or revise a mission in the editor, test-play it, and complete its exported version in the game.
- [ ] Run the validator against the released packs and confirm it rejects the unreachable fixture.
- [ ] Replay a recorded campaign attempt to its expected final state.

## 3. Portfolio v1

### 3.1 Enroll a sample class and assign missions

- [ ] Add the classroom, membership, and assignment models to the ASP.NET Core service.
- [ ] Add PostgreSQL migrations for these models.
- [ ] Add teacher sign-in.
- [ ] Create a sample classroom owned by a demo teacher.
- [ ] Give the sample classroom a join code.
- [ ] Redeem the join code through the enrollment API.
- [ ] Let the learner choose a classroom alias during enrollment.
- [ ] Create an assignment for a specific published mission and pack version.
- [ ] Return assigned missions for the signed-in membership.
- [ ] Serve the pinned pack version from the pack endpoint.
- [ ] List the learner's assignments in the game.
- [ ] Open an assigned mission from the class view.

### 3.2 Play offline and sync learning events

#### Client and local storage

- [ ] Cache the assigned pack for offline play.
- [ ] Link new assigned attempts to the assignment ID and cached pack version.
- [ ] Give each queued learning event a stable ID.
- [ ] Queue the allowed classroom event fields in the transaction that saves the attempt and command.
- [ ] Submit queued events in attempt sequence when the service is reachable.
- [ ] Remove an event from the pending queue after the server acknowledges it.
- [ ] Show when an attempt has results waiting to sync.

#### Service ingestion

- [ ] Verify that each incoming attempt belongs to the signed-in membership and assignment.
- [ ] Reject event fields outside the classroom event schema so snapshots and free-text answers stay local.
- [ ] Enforce uniqueness of event IDs and attempt-sequence pairs.
- [ ] Acknowledge an already accepted event when the client retries.
- [ ] Report a sequence gap so the client can resend the missing events in order.
- [ ] Verify that a failed upload leaves pending events available for retry.
- [ ] Verify that retrying an acknowledged batch leaves report totals unchanged.
- [ ] Verify recovery when an event batch arrives out of order.

### 3.3 Build the teacher report

- [ ] Check class ownership before returning a teacher report.
- [ ] List mission assignments and learner completion in Razor Pages.
- [ ] Count independent outcomes by skill from accepted events.
- [ ] Count supported outcomes by skill from accepted events.
- [ ] Display observed outcome counts beside any percentages.
- [ ] Display the most common authored misconception tags.
- [ ] Verify that retries and prerequisite events contribute one final outcome per job run.
- [ ] Verify that a teacher cannot access another teacher's class report.

### 3.4 Review content and polish the game

#### Desktop UI refresh

- [x] Set the resizable desktop window to open at 1440 × 900.
- [x] Give all three missions consistent briefings, maps, challenge panels, and debriefs.
- [x] Update Local Packs with map previews and saved-attempt controls.
- [x] Update Classroom with separate enrollment, downloaded assignments, and sync status.
- [x] Give Mission history its own page with attempt status and skill results.
- [x] Update the Mission Editor with a draft library, responsive map and inspector, and focused validation feedback.
- [x] Verify narrow-window layouts and the editor's draft-to-export flow in Godot.

Follow the [desktop UI checks](docs/portfolio-v1.md#check-the-desktop-ui) to repeat the verification.

#### Content, accessibility, and performance

- [ ] Review the challenge list against all five planned skills.
- [ ] Bring the challenge bank to about 25 authored questions across the three missions.
- [ ] Check each published answer and accepted equivalent by hand.
- [ ] Check that each visual hint matches the quantities and units in its prompt.
- [ ] Play each optional objective with the published starting resources.
- [ ] Complete the learner flow using keyboard controls only.
- [ ] Complete the learner flow using pointer controls.
- [ ] Check route, objective, and feedback indicators without relying on colour.
- [ ] Verify that the full learner flow stays untimed.
- [ ] Measure board performance on the development Mac against the 60 FPS target.
- [ ] Replace placeholder tiles and icons with original or licensed assets.
- [ ] Add the planned sound effects to gameplay actions.
- [ ] Record asset credits in `CREDITS.md`.

### 3.5 Package and demonstrate the release

- [ ] Run the xUnit core and content tests in GitHub Actions.
- [ ] Run pack validation and replay fixtures in GitHub Actions.
- [ ] Run classroom integration tests in GitHub Actions.
- [ ] Configure desktop exports to build from release tags.
- [ ] Smoke-test the macOS export against the campaign and local saves.
- [ ] Smoke-test the Windows export against the campaign and local saves.
- [ ] Record a gameplay clip showing the trade-off between both Clinic Crossing routes.
- [ ] Capture the editor's draft-to-export flow with a sample mission change.
- [ ] Save matching validator and replay output for the demo.
- [ ] Tag the desktop release with the validated content packs.

**Milestone check**

- [ ] Assign a mission in the sample classroom, finish it offline, reconnect, and compare the teacher report with the learner debrief.
- [ ] Complete a mission from a tagged desktop build on each target platform.
