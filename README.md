# Bridge Lab: Storm Response

**A 2D mission-based maths game about reconnecting an island after a storm.**

Repair bridges, restore power, and deliver supplies. Use fractions and ratios to measure materials, compare routes, and decide what to repair with a limited budget. Each correct plan changes the map and opens new options for the crew.

**Project status** · Campaign, mission editor, and sample classroom. See the [Portfolio v1 runbook](docs/portfolio-v1.md) for Docker PostgreSQL, local testing, and release checks.

## Run locally

1. Install Godot 4.8 .NET and the .NET 10 SDK.
2. In the Godot Project Manager, select **Import**, choose [game/project.godot](game/project.godot), and open the project.
3. Choose **Run Project** (F5). The desktop game opens at **1440 × 900** and can be resized.
4. Start **Clinic Crossing** from mission selection. Complete each campaign mission to unlock the next, or use **Local Packs** to open a mission exported from the editor.

Campaign play, local packs, and the mission editor run offline. To enroll a learner and download assignments, follow the [classroom setup](docs/portfolio-v1.md#run-the-classroom).

## Players and learning goals

Bridge Lab is designed for middle-school learners and the teachers who guide them. A mission ends when the player meets its response objectives, such as delivering two supply crates to a clinic. Learners can retry an answer, use a visual hint, and replay missions in their own time.

| Skill | Where it appears in play | What the learner demonstrates |
| --- | --- | --- |
| Equivalent fractions | Compare measurements on bridge plans and material inventory. | Identify two fractions that represent the same length. |
| Adding fractions | Combine planks or cable sections to meet a repair specification. | Sum lengths with common or different denominators. |
| Subtracting fractions | Check how much cable, fuel, or timber remains after a job. | Calculate the remaining quantity and explain it with a visual model. |
| Unit rates | Compare fuel use per hour or supply capacity per trip. | Use a per-unit quantity to compare two plans. |
| Scaling ratios | Prepare a supply mix for shelters with different needs. | Scale both quantities while preserving their relationship. |

## Gameplay

1. **Survey the map.** Read the mission brief, inspect damaged routes and destination needs, and check the depot's stock.
2. **Choose a job.** Pick a repair, power allocation, or delivery. The map shows its material requirements, prerequisites, and strategic payoff.
3. **Work out the maths.** Complete a challenge embedded in the job. Use a measurement strip, number line, or ratio table to inspect the quantities. An incorrect answer gives feedback and another attempt.
4. **Commit the action.** A successful check updates the simulation. The crew spends materials, connects a route, powers a site, or delivers supplies according to the agreed plan.
5. **Review and replay.** The debrief shows the map changes, objective results, and skills solved independently or with support. Replay to explore a different route or practise a skill.

### Simulation rules

- The map is a grid overlaid with a route network. Routes connect depots, shelters, clinics, and power sites. A damaged crossing closes its route until repaired. Footpaths carry hand deliveries, and cart routes support larger cargo.
- Repairs and deliveries use explicit player actions. The simulation checks route access, capacity, inventory, and prerequisites before committing an action. It then updates resources, connectivity, site state, and objectives together.
- A challenge stays tied to the job that opened it. The job and its resource cost are rechecked at commit. Wrong answers and hints update the learning history. Materials are spent when the confirmed action succeeds.
- Multiple plans can satisfy a mission. Materials, route capacities, and optional objectives give each plan different consequences. If a player reaches a dead end, the game explains the unmet requirement and offers a mission restart.
- Save and resume restore the committed map, crew stock, objective progress, and active challenge. Restart starts a fresh attempt, with past results available in the mission history.

### Campaign and example mission

| Mission | Map problem | Trade-off and skills |
| --- | --- | --- |
| **Clinic Crossing** | A washed-out bridge blocks deliveries from the depot to a clinic. | Repair a short footbridge and carry crates one at a time, or spend more timber on a cart route and deliver both crates in one trip. Practise equivalent fractions and addition. |
| **Keep the Lights On** | Two sites need power and the crew has a limited fuel stock. | Allocate fuel by runtime and choose which site to restore first. Practise fraction subtraction and unit rates. |
| **Island Supply Run** | Several shelters need supply kits in different quantities. | Scale each kit, choose routes with enough carrying capacity, and preserve materials for optional objectives. Combine ratios, rates, and resource planning. |

In *Clinic Crossing*, the short span needs `1½ m` of timber. The depot has two `¾ m` sections that can be joined at the bridge's centre support. A player who chooses `6/8 m` sees both sections placed on a number line and can count six quarters. An equivalent question offers another chance to apply the rule. When the repair succeeds, the game consumes both sections and opens the foot route. The learner can then take the direct route in two trips or replay and try the cart route in one.

## Features by milestone

| Milestone | Features | Completion checks |
| --- | --- | --- |
| **Playable slice** | One complete Clinic Crossing board with two routes, a depot, cargo, job-linked questions, visual feedback, a debrief, and local save/resume. | Finish by both routes. Confirm that a wrong answer leaves the route blocked and stock unchanged, then that a correct answer enables a repair. Resume an interrupted attempt. |
| **Alpha** | Three mission types, five skills, multiple choice and exact fraction entry, adaptive practice, progress history, deterministic replay, and an editor with draft, validation, test-play, and pack export. | Author a mission in the editor and play the published pack in the game. Verify reachable objectives and replay a recorded run to the same result. |
| **Portfolio v1** | Three polished missions, about 25 authored challenges, optional objectives, offline campaign play, class enrollment and assignment, a connected teacher report, and tagged desktop builds. | Assign a mission in a demo classroom. Complete it offline, reconnect, and see accurate independent and supported results in the teacher report after sync. |

### Screens, controls, and accessibility

| Screen | What the player or teacher can do |
| --- | --- |
| Mission selection and briefing | Preview the map and objectives, then use **Start mission** or **Resume mission**. Campaign progress unlocks the next mission. |
| Mission board | Inspect crossings and crate totals in Clinic Crossing, fuel and runtime in Keep the Lights On, and kit stock, route capacity, and the barge bonus in Island Supply Run. |
| Challenge panel | Read the prompt, submit an answer, request a hint, use the visual model, and return to the job or map. |
| Debrief | Review the completed map, objective results, and skill outcomes. Choose **Replay mission** or **Mission selection**. |
| Local Packs | Select an exported pack version, view its map and briefing, then choose **Play exported mission** or **Resume saved attempt**. |
| Classroom | Join with a code and alias, refresh downloaded assignments, start or resume them offline, and see whether results are waiting to sync. |
| Mission history | Review dated campaign attempts, including completed, unfinished, and dead-end runs, with independent and supported results where available. |
| Mission Editor | Open a published mission as a draft, start from a template, or reopen a saved draft. Edit the map and inspector fields, then use **Save Draft**, **Validate**, **Test Play**, or **Export Pack**. |
| Teacher dashboard | Open a class, assign a published mission, and review completion, support use, practice needs, and common misconceptions by skill. |

Use Tab to move between controls and Enter to activate the focused button. In the editor, use arrow keys to move the map cursor and Enter to apply the selected tool. On narrow windows, mission and editor panels stack, and scrollable pages follow keyboard focus. Routes and objectives use icons, labels, and shapes alongside colour. Hints have written explanations, and missions are untimed.

## Assessment and adaptation

- Challenges carry a primary skill, difficulty, an answer specification, a visual model, and authored feedback. The skill graph defines prerequisites. Each job has a pool of eligible challenges and serves one at a time. A challenge may include a group of equivalent variants for a retry.
- Multiple-choice distractors can carry a misconception tag such as `add_denominators`. Exact fraction entry uses integer numerator and denominator pairs. Equivalent fractions pass the same correctness check.
- Record the first submission and any hint use. After two incorrect submissions on a job challenge, offer one suitable prerequisite question if one is available. Then return to the original objective with an equivalent variant when available. The learner can continue the job after solving its challenge.
- Report an outcome for each job run as **independent** when the first submission is correct without a hint, **supported** when the learner succeeds after a hint, error, or prerequisite activity, and **incomplete** until a correct submission. Link prerequisite practice and retries to the same job-run ID so each run contributes one outcome.
- The teacher report shows mission assignments and completion, independent and supported outcomes by skill, and counts of selected misconception-tagged answers. Show the number of observed outcomes alongside any percentages.

## Tech stack

| Area | Planned choice |
| --- | --- |
| Desktop client | Godot 4.8 .NET and C#. Custom map controls draw mission and editor grids, and themed `Control` scenes provide the menus, boards, and forms. Target macOS and Windows. |
| Gameplay core | A plain .NET library for grid and route queries, command validation, objective evaluation, rational arithmetic, challenge selection, and deterministic replay. |
| Content and local saves | Versioned JSON mission packs with `System.Text.Json`. SQLite stores snapshots, attempt history, command logs, and a sync outbox in the desktop client. |
| Classroom service | ASP.NET Core and Docker PostgreSQL with Npgsql and versioned SQL migrations. A JSON API handles enrollment, assigned missions, and learning-event sync. |
| Teacher dashboard | ASP.NET Core Razor Pages in the same service, with teacher sign-in, class-scoped access, and summary queries over accepted events. |
| Testing and delivery | xUnit for the core and content pipeline. GitHub Actions for unit tests, content validation, replay fixtures, service integration tests, and tagged desktop exports. |
| Operations and assets | Docker Compose for local service development. Original or licensed tiles, icons, and sound effects, with asset credits recorded in `CREDITS.md`. |

## Architecture

```mermaid
flowchart LR
    Game[Godot game scenes] --> Sim[Simulation and assessment core]
    Editor[Godot mission editor] --> Content[Content loader and validator]
    Editor --> Game
    Content --> Sim
    CI[Headless validator and replay runner] --> Content
    CI --> Sim
    Game --> Local[(SQLite saves and outbox)]
    Sync[Client sync worker] --> Local
    Sync --> API[Classroom API]
    Teacher[Teacher dashboard] --> API
    API --> DB[(PostgreSQL)]
```

| Component | Responsibility |
| --- | --- |
| Godot presentation | Show the current mission, accept input, render authoritative state, and animate the change after a committed action. Use the same play scene for campaigns and editor playtests. |
| Simulation core | Apply validated commands such as `StartJob`, `SubmitAnswer`, `RequestHint`, `CommitRepair`, and `DeliverSupplies`. Return the next state and typed events for the UI, local history, and eventual sync. |
| Assessment core | Check answers, select feedback and follow-ups, and classify skill outcomes. Consume authored skill links and deterministic variation rules. Keep it in the core so tests, game, and replay share the same logic. |
| Content pipeline | Edit a draft, validate it, test-play it, and export an immutable versioned pack. Check IDs, links, answer rules, objective graph reachability, and referenced assets. Run scenario fixtures against required completion paths and their resource costs. |
| Local persistence | Store snapshots and ordered commands. Write the updated attempt, command, and any queued classroom events in one SQLite transaction. Pin the attempt to a content version, rules version, and seed. Keep the matching content pack available while a save or replay depends on it. |
| Classroom service | Enroll learners under a classroom alias, manage assignments, ingest retry-safe event batches, and query results within the teacher's own class. The local simulation runs independently of service availability. |

### Play, authoring, and classroom flows

- **Play** · Input becomes a command. The core validates it against the current state and returns the next state and events. A successful local write commits the result. Godot then updates the display and plays feedback.
- **Replay** · Start from the recorded rules version, content version, snapshot origin, and seed. Apply commands in sequence and compare the resulting mission state with recorded checkpoints. Order generated choices deterministically. Keep timestamps and visual animation outside rule decisions.
- **Authoring** · Save a draft, repair validation errors, and launch the gameplay scene with a temporary copy. On return, the editor keeps the same draft. Publish a new pack version when it passes validation. Editor playtests use their own attempts.
- **Classroom sync** · The learner downloads assigned missions when connected. Subsequent play can run from the cached pack. For enrolled attempts, the client submits queued events in sequence, and the server acknowledges already accepted IDs on retry. The teacher dashboard reads confirmed events. The learner can see when results are waiting to sync.

## Data model

All campaign content uses stable IDs. Quantities use exact rational values with a unit when a unit applies. Map coordinates are zero-based. Mission attempts reference immutable published content so a revised mission preserves the meaning of historical results.

### Authored content

| Entity | Key fields | Purpose |
| --- | --- | --- |
| `MissionPack` | `id`, `version`, `schema_version`, `skills[]`, `missions[]`, `challenges[]` | Versioned bundle shared by the game, editor, validator, and assignments. |
| `MissionDef` | `id`, `title`, `briefing`, `width`, `height`, `tiles[]`, `sites[]`, `routes[]`, `jobs[]`, `objectives[]`, `initial_stock` | Static map and starting conditions for one mission. |
| `SiteDef` | `id`, `position`, `kind`, `power_status`, `initial_stock`, `required_supplies` | Depot, clinic, shelter, or power site. Holds initial conditions for the runtime site. |
| `RouteDef` | `id`, `site_a_id`, `site_b_id`, `cells[]`, `transport_mode`, `capacity`, `initial_status` | A traversable connection with a foot or cart capacity once open. |
| `JobDef` | `id`, `kind`, `target_id`, `prerequisite_ids[]`, `resource_costs`, `challenge_ids[]`, `effects[]` | A repair, allocation, or delivery and its linked challenges and state changes. |
| `ObjectiveDef` | `id`, `required`, `prerequisite_ids[]`, `completion_rule` | One required or optional goal, such as delivering two crates to the clinic. |
| `SkillDef` | `id`, `title`, `prerequisite_skill_ids[]` | Skill vocabulary and progression used by adaptation and reports. |
| `ChallengeDef` | `id`, `skill_id`, `difficulty`, `prompt`, `answer`, `visual_model`, `hint`, `variant_group_id` | Question, answer rules, and instructional feedback used within a job. |

### Runtime and reporting

| Entity | Key fields | Purpose |
| --- | --- | --- |
| `MissionAttempt` | `id`, `profile_id`, `mission_id`, `pack_id`, `pack_version`, `rules_version`, `seed`, `status`, `assignment_id?` | Identity and reproducibility for one playthrough. Local player and optional classroom assignment link through the attempt. |
| `MissionState` | `attempt_id`, `command_sequence`, `site_states`, `route_states`, `stock`, `completed_objectives`, `active_job`, `challenge_state` | Snapshot sufficient to resume the current board and learning flow. |
| `CommandRecord` | `attempt_id`, `sequence`, `command_type`, `payload` | Ordered inputs applied during replay. |
| `LearningEvent` | `id`, `attempt_id`, `sequence`, `type`, `job_run_id?`, `challenge_id?`, `skill_id?`, `payload` | Assessment and completion data. The first event identifies the assignment and content version. Event sequence is separate from command sequence. Event IDs and `(attempt_id, sequence)` pairs are unique. |
| `Classroom`, `ClassMembership` | `classroom_id`, `teacher_id`, `join_code`, `membership_id`, `learner_alias` | Class ownership and pseudonymous learner membership for the connected mode. |
| `MissionAssignment` | `id`, `classroom_id`, `mission_id`, `pack_id`, `pack_version` | The specific published mission assigned to a class. |

Example fraction challenge for the footbridge job

```json
{
  "id": "clinic-footbridge-add-01",
  "skill_id": "fraction_addition",
  "difficulty": 1,
  "prompt": "Two planks each measure 3/4 m. How long are they together?",
  "answer": {
    "type": "multiple_choice",
    "correct_option_id": "six_quarters",
    "options": [
      { "id": "six_quarters", "label": "6/4 m" },
      {
        "id": "six_eighths",
        "label": "6/8 m",
        "misconception_id": "add_denominators",
        "feedback": "The pieces are already quarters. Count how many quarters you have."
      },
      { "id": "three_quarters", "label": "3/4 m" }
    ]
  },
  "visual_model": { "type": "number_line", "units_per_mark": { "numerator": 1, "denominator": 4 }, "unit": "m" },
  "hint": "Start at 3/4 and move forward by three more quarters.",
  "variant_group_id": "add_like_denominators"
}
```

### Classroom API

| Endpoint | Responsibility |
| --- | --- |
| `POST /api/v1/enrollments` | Redeem a class join code and establish a learner membership. |
| `GET /api/v1/assignments` | Fetch assignments available to the signed-in membership, with the pinned pack version. |
| `GET /api/v1/packs/{packId}/versions/{version}` | Fetch a published content pack for the local cache. |
| `POST /api/v1/learning-events/batch` | Validate and persist an ordered batch for a classroom attempt. Acknowledge replayed events by ID and report sequence gaps so the client can retry. |

The teacher interface queries the same service for reporting. The service checks class ownership for every teacher report. The synced payload carries membership and assessment references, observed outcome categories, and authored misconception tags. Saved game snapshots and free-text responses stay on the device. Portfolio demonstrations use a sample classroom.

## Verification and quality targets

| Area | Planned checks |
| --- | --- |
| Simulation | Test reachability, route capacity, resource commitments, objective ordering, alternate routes, duplicate input, and actions rejected for insufficient stock. Verify that a failed action leaves committed state intact. |
| Learning | Test rational equivalence, incorrect option feedback, prerequisite selection, the return from remediation, and independent versus supported scoring. Manually verify visual models and question accuracy. |
| Content | Validate each published pack and play a recorded successful scenario for each required mission outcome. Include a fixture using each Clinic Crossing route and an unreachable objective that the validator rejects. |
| Persistence and replay | Verify restart, process relaunch during a challenge, save/resume after repair, and deterministic replay for the same content version, rules version, seed, and commands. |
| Classroom sync | Exercise offline completion, reconnection, repeated and out-of-order batches, class ownership, and reconciliation between submitted events and dashboard counts. |
| UX and delivery | Target 60 FPS on the development Mac for campaign-sized maps. Test the complete learner flow with keyboard and pointer, check non-colour indicators, and smoke-test both desktop exports. |

## Project layout

```text
bridge-lab-storm-response/
  README.md
  game/
    Scene/         Godot screens for play, briefing, and editing
    UI/            Shared theme and page layouts
    Scripts/       Game UI, simulation, persistence, and content tooling
    Content/       Authored missions and versioned packs
    Assets/        Game artwork and sounds
  shared/           Classroom contracts shared by the game and server
  tests/            Core, content, replay, and classroom integration tests
  tools/            Headless validators and replay runner
  server/           Classroom API, teacher dashboard, and database migrations
  docs/             Design decisions, demo walkthrough, and release details
  .github/workflows/
  CREDITS.md
```

## Roadmap

| Weeks | Focus | Exit criteria |
| --- | --- | --- |
| 1–2 | Mission board, grid and route models, inventory, and Clinic Crossing prototype. | A playable build opens a route and delivers crates. Both repair paths can reach the clinic. |
| 3–4 | Fraction challenges, visual hints, learning events, debrief, and local persistence. | Wrong and correct answers produce the expected feedback and state effects. Save and resume work during a challenge. |
| 5–6 | Adaptive practice, content-pack format, deterministic replay, and headless validation. | A run can be reproduced from its command log. Invalid content fails validation. Reports can distinguish independent and supported outcomes. |
| 7–8 | Visual editor and campaign expansion. | Draft, validate, test-play, and publish from the editor. All three missions are playable with their planned skill coverage. |
| 9–10 | Classroom enrollment, assignments, event sync, and teacher dashboard. | A seeded class can complete a mission offline and sync results on reconnect. The teacher sees accurate outcomes and misconception totals. |
| 11–12 | Content review, accessibility, art and audio polish, regression tests, and desktop packaging. | About 25 challenges, three validated missions, tagged desktop builds, a gameplay clip, and a teacher dashboard demo using sample classroom data. |

## Validate a mission pack

The briefing loads the pack version selected by `game/Content/catalog.json`. Saves keep their original pack version, so publish edits as a new numbered JSON file and keep older versions available. From the repository root, run `tools/validate-content.sh` to check the bundled versions, replay the scenario fixtures, and exercise the expected unreachable-route failure.

To check the archived schema 1 Clinic Crossing pack on its own, run the headless validator against both route fixtures.

```sh
dotnet run --project tools/MissionPackValidator -- game \
  game/Content/bridge-lab-core/1.json \
  tools/MissionPackValidator/Fixtures/clinic-footbridge.json \
  tools/MissionPackValidator/Fixtures/clinic-cart.json
```

Use `tools/MissionPackValidator/Fixtures/clinic-unreachable.pack.json` in place of the pack path to exercise the insufficient-timber failure. The validator reports the first invalid field or failed action and exits with status 1.

## Reproduce a mission attempt

Each scenario above records commands in a temporary SQLite database and verifies the resulting replay. To verify an actual playthrough, use **Project → Open User Data Folder** in Godot to find `clinic-crossing.db`. List the saved attempt IDs and pass one to the headless runner.

```sh
sqlite3 -readonly "/path/to/clinic-crossing.db" \
  'SELECT attempt_id FROM clinic_attempts ORDER BY updated_at DESC;'
dotnet run --project tools/MissionPackValidator -- replay game \
  "/path/to/clinic-crossing.db" "<attempt-id>"
```

The runner loads the attempt's pinned mission pack and rules version and checks the logical snapshot after each command. For an older attempt, recording starts from its first resumed checkpoint under this version of the game.

## Portfolio demo

Show both Clinic Crossing routes, including the different material costs and delivery capacities. Demonstrate an incorrect fraction answer, the visual hint, and a successful retry that opens a crossing. Then publish a changed mission from the editor and show a sample class report where independent and supported results are counted correctly. Capture the matching replay and validation output as engineering artefacts for the demo.
