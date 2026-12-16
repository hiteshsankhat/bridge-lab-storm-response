# Portfolio v1 development and demo

## Run the game

Open the [Godot project](../game/project.godot) in Godot 4.8 .NET with the .NET 10 SDK installed. Choose **Run Project** (F5). The default desktop window is **1440 × 900**. Use a separate game window when checking resize behaviour.

## Run the classroom

Start the PostgreSQL container from the repository root. Compose binds PostgreSQL to localhost on port 55432 and keeps its data in a named volume.

```sh
docker compose up -d --wait postgres
export ASPNETCORE_ENVIRONMENT=Development
export Demo__TeacherPassword='<choose a password of at least 12 characters>'
dotnet run --project server -- --urls http://127.0.0.1:5080
```

The service applies its versioned migrations on startup. It reads the development connection string from [appsettings.Development.json](../server/appsettings.Development.json). Specify `ConnectionStrings__Classroom` if you change the Compose port or password. To use a different demo teacher or class code, set `Demo__TeacherUsername` or `Demo__JoinCode` before the first seed. The password is hashed on the first seed. An existing teacher password is retained on restart.

1. Open [Teacher sign-in](http://127.0.0.1:5080/Login). Sign in as `demo-teacher` with the password you provided.
2. Assign **Clinic Crossing** and choose the published version.
3. Run the Godot project and select **Classroom**. Leave the service address at `http://127.0.0.1:5080`, enter `BRIDGE-LAB` and a learner alias, then choose **Join class**. Use **Refresh assignments** to download changes from the teacher.
4. Once the assignment appears under **Downloaded assignments**, stop the web service. Close and reopen the game, open **Classroom**, and select **Start**. To test resume, return to **Classroom** while the assignment is in progress, then choose **Resume**.
5. Complete the assignment offline. Return to **Classroom** and check **Results sync** for the pending-results message. Start the same web service again. The client retries automatically. Check that the pending message clears and compare the teacher report's completion and skill totals with the debrief.

## Check the desktop UI

| Screen | What to verify |
| --- | --- |
| Mission selection | The selected mission displays its map and briefing. Completing the required objectives unlocks the next mission. **Resume mission** restores an interrupted attempt. |
| Clinic Crossing | Repair the footbridge and deliver one crate per trip. Replay using the cart crossing and deliver both crates in one trip. Check the crossing marker, stock totals, and debrief on each route. |
| Keep the Lights On | Allocate two hours to each site. Check the shared fuel, the clinic and shelter markers, and the final **Power restored** debrief. Restart after a plan leaves too little fuel to meet both objectives. |
| Island Supply Run | Assemble two kits for Shelter A and one for Shelter B. Use the barge to deliver Shelter A's two kits in one trip. Check route capacity, shelter progress, and the bonus in the debrief. |
| Local Packs | Open a published export. Change the selected mission or pack version and check that its preview and briefing update. Start a mission, return to **Local Packs**, and use **Resume saved attempt**. |
| Mission history | Open **Mission history** from mission selection. Check dates, status badges, and skill results for the campaign attempts created above. Use **Mission selection** to return. |

Test at the default size and at about **475 px wide**. Tab between controls, activate buttons with Enter, and check that focusing a control scrolls it into view. The campaign screens were also checked at **530 px wide**. The menu checks covered **475 × 610**, and the editor checks covered **475 × 680**.

### Check the editor and a local export

1. Open **Mission Editor** from mission selection. Choose a published mission, then choose **Open as Draft** to revise it or **New from Template** to make a separate pack.
2. Change the title in the **Mission** inspector section. Paint terrain or edit a route and check the map. Focus the grid, move with the arrow keys, and press Enter to apply the selected tool. Resize to a narrow window and check that the map and inspector stack. On a large grid, move the cursor beyond the visible cells to check scrolling.
3. Choose **Save Draft**, then **Validate**. To check error navigation on Clinic Crossing, select **Place or Move Site**, choose the depot, and move it one cell up onto land. Validate again and check that the error appears in **Routes**. Move the depot back before continuing.
4. Choose **Test Play**. Confirm that the draft title appears on the playtest, then use **Return to Editor** to check that the same saved draft and inspector section reopen.
5. Choose **Export Pack**. Note the version in the export message. Choose **Mission selection → Local Packs**, select that version, and choose **Play exported mission**.
6. To reopen the draft later, select **Mission Editor**, choose it under **Saved drafts**, and select **Reopen Draft**. While editing, **Draft library** brings the published missions and saved drafts back into view.

## Reproduce verification

```sh
tools/validate-content.sh
dotnet test tests --filter 'Category!=Classroom'
BRIDGE_LAB_TEST_POSTGRES='Host=127.0.0.1;Port=55432;Database=bridge_lab;Username=bridge_lab;Password=bridge_lab_dev' \
  dotnet test tests --filter Category=Classroom
```

The real Godot client was also checked against Docker PostgreSQL: it downloaded an assigned v4 mission, finished offline with one Supported result, and synced the same completion and result after a restart.

The integration test runs against Docker PostgreSQL in a disposable schema. It drives real offline attempts through the Clinic rules, submits their queued events, retries accepted uploads, and checks report ownership. The validator replays every positive fixture.

## Capture and release

The [67-second desktop walkthrough](demo/portfolio-v1.mp4) shows both Clinic Crossing routes, Keep the Lights On, Island Supply Run, the editor's draft-to-export flow, Local Packs, Mission history, and the learner Classroom with sample data. It was recorded in Godot at 1440 × 900 and includes game audio, English captions, and chapters. The [Clinic Crossing GIF](demo/clinic-crossing.gif) shows the hint, repair, and delivery loop.

The [validation and replay log](demo/validator-and-replay.txt) includes both recorded Clinic routes and the completed attempts for Keep the Lights On and Island Supply Run. The [README screenshot gallery](../README.md#ui-and-screenshots) shows the current screens.

A real-time Godot 4.8 run on the development Mac (Apple M4, Compatibility renderer, 1152 × 720 window) averaged **114.5 FPS** across 2,654 Clinic board frames with a 120 FPS cap. The 95th-percentile frame time was **8.9 ms**. Both desktop exports built locally and the macOS release app passed its startup check.

- When gameplay or layouts change, refresh the walkthrough, GIF, and screenshots. Run `tools/validate-content.sh` and replay the captured campaign attempts. The replay command and database query are in the [README](../README.md#reproduce-a-mission-attempt).
- For release verification, complete the full learner flow once with keyboard only and once with pointer only. Check feedback in grayscale and measure board FPS during map, question, and delivery updates on the development Mac.
- Build a tagged release candidate through the [workflow](../.github/workflows/verify.yml). On both macOS and Windows, launch the exported app, open Clinic Crossing, quit mid-mission, reopen, resume, and complete it. Record the tag and pack version before marking the release ready.
