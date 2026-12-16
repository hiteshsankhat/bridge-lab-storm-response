# Bridge Lab Storm Response roadmap

Follow the milestones in order. Each checkbox is a task you can complete and check off on its own. Finish each sub-milestone when its tasks are complete, then run the milestone check before moving on. The [README](README.md) describes the game design and the target stack.

The playable slice, Alpha, classroom workflows, and desktop UI refresh have been verified. The remaining tasks cover manual content review, complete single-input playthroughs, and verification on tagged desktop builds. [Demo and replay log](docs/portfolio-v1.md#capture-and-release) · [Passing game and classroom CI jobs](https://github.com/hiteshsankhat/bridge-lab-storm-response/actions/runs/49739407139)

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

- [x] Sketch a grid with the depot, clinic, and two alternative crossings.
- [x] Give each site, route, repair job, and objective a stable ID.
- [x] Write the mission briefing around the clinic's two-crate request.
- [x] Write the expected state after each step of the footbridge route.
- [x] Write the expected state after each step of the cart route.

### 1.2 Implement the mission rules in the C# core

#### Map and inventory

- [x] Represent a site and its grid position.
- [x] Represent a route with endpoints, cells, capacity, and open or blocked status.
- [x] Add a route query that finds an open path between two sites for a given cargo size.
- [x] Represent timber quantities as exact numerator and denominator pairs with a unit.
- [x] Add the depot and clinic inventories to the mission state.
- [x] Define the initial mission state from the Clinic Crossing starting conditions.

#### Repairs, deliveries, and objectives

- [x] Define each repair job's target route and timber requirement.
- [x] Check that a repair targets a crossing that is still blocked.
- [x] Check that the required timber is available before a repair can commit.
- [x] Commit the timber deduction and route opening in one state update.
- [x] Check that a delivery has an open route to its destination.
- [x] Check the requested crate count against the route's per-trip capacity.
- [x] Check the requested crate count against the depot's remaining stock.
- [x] Commit the crate transfer in one state update.
- [x] Complete the mission when the clinic receives its second crate.
- [x] Verify that delivery over a blocked route leaves the state intact.
- [x] Verify that a two-crate delivery is rejected on the footbridge.
- [x] Verify that a repair with insufficient timber leaves the stock and crossing intact.
- [x] Verify that repeating an already committed repair spends timber only once.

### 1.3 Add job-linked fraction questions

- [x] Author the footbridge question asking for the total of two `¾ m` sections.
- [x] Write targeted feedback for the `6/8 m` answer choice.
- [x] Write a number-line hint that shows two jumps of `¾ m`.
- [x] Author a cart question that checks whether `8/4 m` meets the `2 m` repair requirement.
- [x] Open the appropriate question when a player starts a repair job.
- [x] Record each submitted choice against the active job run.
- [x] Record hint use against the active job run.
- [x] Keep the question open for another attempt after a wrong answer.
- [x] Make a correct answer unlock confirmation for that repair job.
- [x] Recheck the active job and its current cost when the player confirms the repair.
- [x] Record an independent outcome for a first-try correct answer without a hint.
- [x] Record a supported outcome for success after a hint or wrong answer.
- [x] Keep an unsolved job's outcome incomplete.
- [x] Verify that a wrong answer leaves the timber stock and crossing status intact.
- [x] Verify that a solved question leaves the crossing blocked until confirmation.

### 1.4 Build the learner screens in Godot

#### Briefing and mission board

- [x] Create the briefing screen with a button that opens Clinic Crossing.
- [x] Render the grid, sites, and routes on the mission board.
- [x] Add a distinct label or icon for each route's open or blocked status.
- [x] Display the depot's current stock.
- [x] Display the clinic's progress toward two crates.
- [x] Show a selected repair's timber cost and the route's capacity.
- [x] Connect the repair button to the core's start-job command.
- [x] Connect the delivery controls to the core's delivery command.
- [x] Display the reason when a delivery or repair is rejected.

#### Challenge panel and input

- [x] Display the active question and its answer choices.
- [x] Show the feedback associated with the submitted answer.
- [x] Render the footbridge number line on request.
- [x] Show the written hint alongside the number line.
- [x] Expose **Confirm Repair** after the question is solved.
- [x] Add a way to cancel the job and return to the board.
- [x] Add directional keyboard navigation on the board.
- [x] Map Enter to the focused confirmation or answer action.
- [x] Map Esc to the relevant back or cancel action.

### 1.5 Save, resume, and debrief

- [x] Assign an attempt ID when a new mission starts.
- [x] Store the attempt's mission version, rules version, and seed.
- [x] Write the mission snapshot to local SQLite after each accepted command.
- [x] Include the active job, challenge, answer history, and hint state in the saved snapshot.
- [x] Refresh the board after the local write succeeds.
- [x] Restore the newest in-progress attempt from a **Resume** action.
- [x] Start a fresh attempt when the player chooses **Restart**.
- [x] Retain the previous attempt for history.
- [x] Show committed repairs and delivery totals in the debrief.
- [x] Show each job's learning outcome in the debrief.
- [x] Add a **Replay Mission** action that starts from the original mission state.
- [x] Verify that a process relaunch during a question restores the same question and support history.
- [x] Verify that a process relaunch after repair restores the open crossing and the deducted stock.

**Milestone check**

- [x] Complete the footbridge route in two trips and confirm `½ m` of timber remains.
- [x] Complete the cart route in one trip and confirm `0 m` of timber remains.
- [x] Run a wrong answer, visual hint, correct retry, repair confirmation, and delivery in one playthrough.

## 2. Alpha

### 2.1 Load and validate versioned mission packs

- [x] Define the JSON pack format with pack ID, pack version, and schema version.
- [x] Move the Clinic Crossing map, starter inventory, and objectives into a pack.
- [x] Move the repair jobs and their challenge links into the same pack.
- [x] Load the JSON pack through `System.Text.Json` at the mission entry point.
- [x] Reject unsupported schema versions with a clear error.
- [x] Check for duplicate stable IDs within the appropriate scope.
- [x] Check that referenced sites, routes, jobs, skills, and challenges exist.
- [x] Check that site positions and route cells are within the grid.
- [x] Check answer specifications and their units.
- [x] Check that referenced assets exist.
- [x] Check for cycles in prerequisite links.
- [x] Check that each required objective has a reachable prerequisite chain.
- [x] Add a scenario fixture that proves the footbridge route is achievable with the published stock.
- [x] Add a scenario fixture that proves the cart route is achievable with the published stock.
- [x] Add an invalid fixture with a required objective that the available stock makes unreachable.
- [x] Make validation fail when a required objective's scenario cannot finish under the published route and stock rules.
- [x] Run structural checks and scenario fixtures from a headless validator.
- [x] Resolve saved attempts against their original pack version after a content update.

### 2.2 Extend assessment and adaptive practice

#### Exact answers and authored support

- [x] Define the five campaign skills and their prerequisite links.
- [x] Add numerator and denominator fields to the challenge panel.
- [x] Give a clear input error for a zero denominator.
- [x] Compare equivalent fractions using exact arithmetic.
- [x] Associate authored misconception tags with relevant distractors.
- [x] Group equivalent retry questions by their authored variant group.
- [x] Add a measurement-strip visual model for lengths and remaining quantities.
- [x] Add a ratio-table visual model for rates and scale factors.

#### Prerequisite practice and scoring

- [x] Count wrong submissions on the main question for the current job run.
- [x] Offer one suitable prerequisite question after two incorrect main-question submissions, when available.
- [x] Return the learner to the job's original skill after the prerequisite activity.
- [x] Select an equivalent retry variant when one is available.
- [x] Keep all retries and prerequisite practice tied to the original job-run ID.
- [x] Preserve one outcome for the job when the learner completes prerequisite practice and then solves it.
- [x] Verify the retry flow for a challenge without an eligible prerequisite question.
- [x] Verify that mathematically equivalent exact answers receive the same result.

### 2.3 Log commands and reproduce attempts

- [x] Record accepted commands with the attempt ID and command sequence.
- [x] Write the accepted command and its latest snapshot in one SQLite transaction.
- [x] Give learning events a sequence independent of command order.
- [x] Make challenge choice reproducible from the attempt seed and stable candidate order.
- [x] Keep timestamps and animation state out of rule decisions.
- [x] Build a headless replay runner that opens the pinned pack and rules versions.
- [x] Apply the command log in sequence starting from the recorded initial state or snapshot.
- [x] Compare replay checkpoints with the recorded logical state.
- [x] Verify replay of a run that includes a wrong answer, prerequisite practice, and recovery.

### 2.4 Expand the campaign

#### Keep the Lights On

- [x] Draw a map with two sites needing power and a shared fuel supply.
- [x] Specify each site's fuel consumption rate and runtime requirement.
- [x] Implement the power allocation job with exact fuel costs.
- [x] Author a fraction-subtraction question about remaining fuel.
- [x] Author a unit-rate question about fuel consumption.
- [x] Record a successful scenario that reaches the required power objectives.

#### Island Supply Run

- [x] Draw a map with shelters, supply routes, and different carrying limits.
- [x] Specify the ratio for each shelter's supply kit.
- [x] Implement kit assembly using scaled quantities from the depot stock.
- [x] Author a ratio-scaling question for a shelter order.
- [x] Author a rate comparison for two delivery plans.
- [x] Add an optional objective that rewards preserving supplies or choosing a suitable route.
- [x] Record a successful scenario that reaches all required shelter objectives.

#### Mission selection and progress

- [x] List all three missions on the mission-selection screen.
- [x] Unlock the next mission when the current mission's required objectives are met.
- [x] Show completed attempts in local history.
- [x] Show independent and supported results by skill in local history.
- [x] Explain which required objective has become unreachable when the player reaches a dead end.
- [x] Offer a restart from the dead-end screen.

### 2.5 Build the mission editor

#### Draft editing

- [x] Open a new or existing mission as a draft.
- [x] Add a tool to paint grid tiles.
- [x] Add a tool to place and move sites.
- [x] Add a tool to connect sites with routes.
- [x] Add fields for route capacity and initial status.
- [x] Add fields for job targets, prerequisites, costs, and effects.
- [x] Add fields for required and optional objectives.
- [x] Add fields for challenge answers, visual models, and feedback.
- [x] Save the editable draft locally.

#### Validate, test-play, and export

- [x] Run the shared pack validator on the current draft.
- [x] Show validation errors next to the relevant content where possible.
- [x] Launch the normal gameplay scene with a temporary copy of the draft.
- [x] Store editor playtests under their own attempt IDs.
- [x] Return from a playtest to the same draft.
- [x] Export a valid draft as a new immutable pack version.
- [x] Open the exported pack from the game.

**Milestone check**

- [x] Finish all three missions from the mission-selection screen.
- [x] Create or revise a mission in the editor, test-play it, and complete its exported version in the game.
- [x] Run the validator against the released packs and confirm it rejects the unreachable fixture.
- [x] Replay a recorded campaign attempt to its expected final state.

## 3. Portfolio v1

### 3.1 Enroll a sample class and assign missions

- [x] Add the classroom, membership, and assignment models to the ASP.NET Core service.
- [x] Add PostgreSQL migrations for these models.
- [x] Add teacher sign-in.
- [x] Create a sample classroom owned by a demo teacher.
- [x] Give the sample classroom a join code.
- [x] Redeem the join code through the enrollment API.
- [x] Let the learner choose a classroom alias during enrollment.
- [x] Create an assignment for a specific published mission and pack version.
- [x] Return assigned missions for the signed-in membership.
- [x] Serve the pinned pack version from the pack endpoint.
- [x] List the learner's assignments in the game.
- [x] Open an assigned mission from the class view.

### 3.2 Play offline and sync learning events

#### Client and local storage

- [x] Cache the assigned pack for offline play.
- [x] Link new assigned attempts to the assignment ID and cached pack version.
- [x] Give each queued learning event a stable ID.
- [x] Queue the allowed classroom event fields in the transaction that saves the attempt and command.
- [x] Submit queued events in attempt sequence when the service is reachable.
- [x] Remove an event from the pending queue after the server acknowledges it.
- [x] Show when an attempt has results waiting to sync.

#### Service ingestion

- [x] Verify that each incoming attempt belongs to the signed-in membership and assignment.
- [x] Reject event fields outside the classroom event schema so snapshots and free-text answers stay local.
- [x] Enforce uniqueness of event IDs and attempt-sequence pairs.
- [x] Acknowledge an already accepted event when the client retries.
- [x] Report a sequence gap so the client can resend the missing events in order.
- [x] Verify that a failed upload leaves pending events available for retry.
- [x] Verify that retrying an acknowledged batch leaves report totals unchanged.
- [x] Verify recovery when an event batch arrives out of order.

### 3.3 Build the teacher report

- [x] Check class ownership before returning a teacher report.
- [x] List mission assignments and learner completion in Razor Pages.
- [x] Count independent outcomes by skill from accepted events.
- [x] Count supported outcomes by skill from accepted events.
- [x] Display observed outcome counts beside any percentages.
- [x] Display the most common authored misconception tags.
- [x] Verify that retries and prerequisite events contribute one final outcome per job run.
- [x] Verify that a teacher cannot access another teacher's class report.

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

- [x] Review the challenge list against all five planned skills.
- [x] Bring the challenge bank to about 25 authored questions across the three missions.
- [ ] Check each published answer and accepted equivalent by hand.
- [ ] Check that each visual hint matches the quantities and units in its prompt.
- [x] Play each optional objective with the published starting resources.
- [ ] Complete the learner flow using keyboard controls only.
- [ ] Complete the learner flow using pointer controls.
- [x] Check route, objective, and feedback indicators without relying on colour.
- [x] Verify that the full learner flow stays untimed.
- [x] Measure board performance on the development Mac against the 60 FPS target.
- [x] Replace placeholder tiles and icons with original or licensed assets.
- [x] Add the planned sound effects to gameplay actions.
- [x] Record asset credits in `CREDITS.md`.

### 3.5 Package and demonstrate the release

- [x] Run the xUnit core and content tests in GitHub Actions.
- [x] Run pack validation and replay fixtures in GitHub Actions.
- [x] Run classroom integration tests in GitHub Actions.
- [x] Configure desktop exports to build from release tags.
- [ ] Smoke-test the macOS export against the campaign and local saves.
- [ ] Smoke-test the Windows export against the campaign and local saves.
- [x] Record a gameplay clip showing the trade-off between both Clinic Crossing routes.
- [x] Capture the editor's draft-to-export flow with a sample mission change.
- [x] Save matching validator and replay output for the demo.
- [ ] Tag the desktop release with the validated content packs.

**Milestone check**

- [x] Assign a mission in the sample classroom, finish it offline, reconnect, and compare the teacher report with the learner debrief.
- [ ] Complete a mission from a tagged desktop build on each target platform.
