# Bridge Lab: Storm Response

**A 2D maths game about reconnecting an island after a storm.** Repair bridges, restore power, and deliver supplies using fractions, unit rates, and ratios. The campaign is designed for middle-school learners. Teachers can assign missions and follow skill results, and authors can build new missions in the Godot editor.

[Watch the 67-second desktop walkthrough](docs/demo/portfolio-v1.mp4) · [Start the game](#getting-started) · [Play the campaign](#campaign-walkthrough) · [Architecture](#architecture) · [Roadmap](ROADMAP.md)

## Demo

![Gameplay GIF showing a number-line hint, the footbridge repair, and two deliveries to the clinic](docs/demo/clinic-crossing.gif)

The walkthrough was captured in Godot at **1440 × 900**. It includes game audio, English closed captions, and the following chapters.

| Time | What you’ll see |
| --- | --- |
| 0:00 | Mission selection and the Clinic Crossing preview |
| 0:02 | Footbridge repair, number-line hint, and two delivery trips |
| 0:14 | Cart crossing repair and one delivery trip |
| 0:21 | Keep the Lights On and its power debrief |
| 0:31 | Island Supply Run and the one-trip barge bonus |
| 0:44 | Mission Editor from draft through testing and export |
| 0:54 | Local Packs and Mission history |
| 1:01 | Sample Classroom, offline resume, and pending sync |

## UI and screenshots

| Screen | What it shows |
| --- | --- |
| [Mission selection](docs/screenshots/mission-selection.png) | Map previews, objectives, campaign unlocks, and start or resume controls |
| [Clinic Crossing board](docs/screenshots/clinic-board.png) | Timber, cargo, route condition, and repair costs |
| [Fraction challenge](docs/screenshots/clinic-challenge.png) | A multiple-choice question and a number-line hint |
| [Clinic debrief](docs/screenshots/clinic-debrief.png) | Delivery totals, route results, and skill outcomes |
| [Keep the Lights On](docs/screenshots/power-board.png) | Shared fuel, runtime planning, and status for the clinic and shelter |
| [Island Supply Run](docs/screenshots/island-board.png) | Kit assembly, shelter progress, and route capacity |
| [Mission Editor](docs/screenshots/mission-editor.png) | The map, inspector, and draft actions in one workspace |
| [Local Packs](docs/screenshots/local-packs.png) | A versioned export with its map and briefing |
| [Mission history](docs/screenshots/mission-history.png) | Dated campaign attempts, status badges, and skill results |
| [Classroom](docs/screenshots/classroom-offline.png) | A downloaded assignment, saved attempt, and pending sync using sample data |

![Clinic Crossing board with the route map, inventory, and repair controls](docs/screenshots/clinic-board.png)

![Mission Editor with the map and inspector side by side](docs/screenshots/mission-editor.png)

Use Tab to move between controls and Enter to activate the focused button. The editor grid uses arrow keys to move the cursor and Enter to apply the selected tool. On narrow windows, mission and editor panels stack, and scrollable pages follow keyboard focus. Routes and objectives use icons, labels, and shapes alongside colour. Missions are untimed.

## Getting started

### Run the desktop game

1. Install **Git**, **Godot 4.8 .NET**, and the **.NET 10 SDK**.
2. Clone the repository and open its directory.

   ```sh
   git clone https://github.com/hiteshsankhat/bridge-lab-storm-response.git
   cd bridge-lab-storm-response
   ```

3. Open the Godot Project Manager. Choose **Import**, select [game/project.godot](game/project.godot), and open the project.
4. Choose **Run Project** (F5). Select **Clinic Crossing**, then **Start mission**. The game opens in a resizable **1440 × 900** desktop window.

Campaign play, the editor, and Local Packs run offline. Classroom enrollment, assignment downloads, and results sync use the separate service.

### Run the classroom service

1. Start Docker and run the following from the repository root. Replace the example with a password you choose for the demo teacher.

   ```sh
   docker compose up -d --wait postgres
   export ASPNETCORE_ENVIRONMENT=Development
   export Demo__TeacherPassword='<choose a password of at least 12 characters>'
   dotnet run --project server -- --urls http://127.0.0.1:5080
   ```

2. Open the teacher sign-in page and log in as `demo-teacher`. Open the sample class and assign a published mission. [Teacher sign-in](http://127.0.0.1:5080/Login)
3. In Godot, select **Classroom**. Use `http://127.0.0.1:5080`, the join code `BRIDGE-LAB`, and a learner alias. Select **Join class**, then use **Refresh assignments** when the teacher updates the list.
4. Choose **Start** or **Resume** on a downloaded assignment. Downloads support offline play. Check **Results sync** after returning to Classroom, and compare the teacher report with the debrief after reconnection.

The runbook covers first-run seeding, offline testing, and Docker PostgreSQL configuration. [Classroom setup and verification](docs/portfolio-v1.md#run-the-classroom)

## Campaign walkthrough

### 1. Clinic Crossing

1. Select **Footbridge** or **Cart crossing**. The footbridge costs **1½ m** and carries one crate per trip. The cart crossing costs **2 m** and carries both crates in one trip.
2. Select **Start repair**. Read the active question. In the opening footbridge example, two ¾ m planks add to **6/4 m**. The cart crossing's **8/4 m** represents **2 m**. **Show hint** opens the visual support for the current question.
3. Select **Confirm repair**. The route opens and the timber is deducted. Deliver once with the cart crossing or twice with the footbridge.
4. Review delivery totals and skill results. Use **Replay mission** to try the other route or **Mission selection** to continue.

### 2. Keep the Lights On

1. Select the clinic and plan a **2-hour** allocation. The clinic uses **¾ L per hour**, so two hours consume **1½ L** of the shared **2½ L**.
2. Answer the remaining-fuel question and choose **Confirm plan**. For the opening question, enter **1/1 L**.
3. Select the shelter and plan **2 hours**. For the opening rate question, enter **1/2 L/h**, then confirm the plan.
4. Check both powered sites and the **Power restored** debrief. Use **Restart mission** if a plan leaves too little fuel for both sites.

### 3. Island Supply Run

1. Select **Shelter A**, set the kit quantity to **2**, and select **Assemble kits**. One A kit uses two water units and one blanket.
2. Choose the **Barge** route and select **Deliver kits**. The barge can carry both kits in one trip, which earns the optional bonus.
3. Select **Shelter B**, assemble **1 kit**, and deliver it. One B kit uses one water unit and two blankets. Read each prompt before answering because a question can ask about a different order size than the current delivery.
4. Review the completed shelter orders, trip count, and bonus in the debrief.

Return to mission selection to resume an interrupted campaign attempt or review **Mission history**. History shows completed, unfinished, and dead-end attempts with skill results where available.

## Create a mission and play the export

1. Open **Mission Editor**. Choose a published mission and select **Open as Draft**, or choose **New from Template** to start a separate pack. **Reopen Draft** loads a saved draft.
2. Edit the title and briefing in **Mission**, then use the map tools and inspector to adjust terrain, sites, routes, jobs, objectives, or challenges.
3. Select **Save Draft**, then **Validate**. Address any issues in the indicated inspector section and run validation again.
4. Select **Test Play** to try the draft. Use **Return to Editor** to reopen the same draft.
5. Select **Export Pack** and note its version. Go to **Mission selection → Local Packs**, select that version, and choose **Play exported mission**. Use **Resume saved attempt** to continue an interrupted run.

## Learning and assessment

| Skill | Example |
| --- | --- |
| Equivalent fractions | Find the quarter-metre representation of a 2 m cart crossing. |
| Adding fractions | Combine two ¾ m sections to repair the footbridge. |
| Subtracting fractions | Calculate how much fuel remains after a planned power allocation. |
| Unit rates | Compare fuel per hour or kits per trip. |
| Scaling ratios | Prepare water and blankets for shelter orders. |

A correct first answer without a hint earns an **independent** outcome. A learner who succeeds after a wrong answer, hint, or prerequisite practice earns a **supported** outcome. After two wrong main-question answers, the game offers one prerequisite question when eligible, then returns to the job. The teacher report aggregates synced completions, skill outcomes, and authored misconception tags.

## Tech stack

| Layer | Technology |
| --- | --- |
| Desktop app | Godot 4.8 .NET with C# on .NET 10, themed `Control` scenes, and custom grid drawing |
| Rules and content | C# command runners, exact rational quantities, and versioned JSON mission packs using `System.Text.Json` |
| Local persistence | SQLite via `Microsoft.Data.Sqlite` for attempts, command logs, and the classroom sync outbox |
| Classroom and reporting | ASP.NET Core APIs and Razor Pages, Npgsql, PostgreSQL 17, and Docker Compose |
| Testing and delivery | xUnit, a headless content validator and replay runner, and GitHub Actions for checks and tagged macOS and Windows exports |

## Architecture

```mermaid
flowchart LR
    UI["Godot campaign and classroom UI"] --> Rules["C# mission and assessment rules"]
    Editor["Godot Mission Editor"] --> Packs["Versioned JSON mission packs"]
    Packs --> Rules
    Rules --> Local[("SQLite attempts, command log and sync outbox")]
    Verify["Headless validator and replay runner"] --> Rules
    Verify --> Local
    Local --> Sync["Classroom sync worker"]
    Sync --> API["ASP.NET Core enrollment, packs and event API"]
    API --> UI
    API --> DB[("PostgreSQL classroom and event data")]
    Teacher["Razor Pages teacher dashboard"] --> DB
```

1. **Load a mission.** The selected pack defines the map, jobs, objectives, and challenges. Saved attempts keep their pack version and seed.
2. **Commit a command.** A UI action proposes a command. The rule runner checks capacity, stock, prerequisites, and the current job. One SQLite transaction records the accepted command, its snapshot, and any queued classroom events.
3. **Render or replay.** Godot shows the committed state after the local write. The replay runner applies the recorded commands to the same content and rules version and compares the resulting checkpoints.
4. **Sync classroom results.** The client downloads assigned packs and uploads queued events in order. The service acknowledges accepted IDs so retries keep report counts stable. Learner snapshots and free-text answers stay local. The teacher dashboard queries accepted results for the teacher’s class.

| Classroom endpoint | Purpose |
| --- | --- |
| `POST /api/v1/enrollments` | Redeem a join code and create a learner membership. |
| `GET /api/v1/assignments` | List assigned missions and pinned pack versions for the signed-in learner. |
| `GET /api/v1/packs/{packId}/versions/{version}` | Download a published pack for offline play. |
| `POST /api/v1/learning-events/batch` | Accept ordered events and return acknowledged IDs or a sequence gap. |

## Checks and troubleshooting

Run these commands from the repository root.

```sh
dotnet build 'game/Bridge Lab Storm Response.csproj'
tools/validate-content.sh
dotnet test tests --filter 'Category!=Classroom'
```

For PostgreSQL integration tests and UI smoke checks, see the [Portfolio v1 runbook](docs/portfolio-v1.md#reproduce-verification). The [demo verification log](docs/demo/validator-and-replay.txt) records content validation and replay results for the four campaign attempts shown in the recording.

- **Godot import asks for a project file.** Choose [game/project.godot](game/project.godot) inside the `game` folder.
- **C# build fails in Godot.** Confirm you opened the .NET edition of Godot and that `dotnet --list-sdks` includes a 10.x SDK.
- **Classroom is unavailable.** Check that the ASP.NET Core service is running at the configured address. Use **Refresh assignments** when it is reachable again.
- **Local Packs is empty.** Validate and export a mission in the editor, then return to Local Packs.

### Reproduce a mission attempt

In Godot, choose **Project → Open User Data Folder** to find `clinic-crossing.db`. List saved campaign attempts and replay one with its ID.

```sh
sqlite3 -readonly "/path/to/clinic-crossing.db" \
  'SELECT attempt_id FROM clinic_attempts ORDER BY updated_at DESC;'
dotnet run --project tools/MissionPackValidator -- replay game \
  "/path/to/clinic-crossing.db" "<attempt-id>"
```

## Project layout

| Path | Contents |
| --- | --- |
| [`game/Scene`](game/Scene) and [`game/UI`](game/UI) | Godot scenes, shared theme, and page layouts |
| [`game/Scripts`](game/Scripts) and [`game/Content`](game/Content) | C# rules, persistence, game UI, and versioned mission packs |
| [`game/Assets`](game/Assets) | Board art, app icon, and gameplay audio |
| [`server`](server) and [`shared`](shared) | Classroom API, teacher dashboard, SQL migrations, and shared contracts |
| [`tests`](tests) and [`tools`](tools) | Automated tests, content validation, replay tools, and fixtures |
| [`docs`](docs) | Runbook, demo media, screenshots, and verification log |

See the [roadmap](ROADMAP.md) for completed milestones and release checks, the [GitHub Actions workflow](.github/workflows/verify.yml) for test and export jobs, and [asset credits](CREDITS.md) for artwork, audio, and content attribution.
