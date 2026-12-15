# Portfolio v1 development and demo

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
3. Run the Godot project. Select **Classroom**, enter `BRIDGE-LAB` and a learner alias, then select **Join class**. **Refresh and download assignments** updates the offline cache.
4. Stop the web service. Close and reopen the game, open **Classroom**, and complete the downloaded assignment.
5. Start the same web service again. The client retries the saved batch automatically. Refresh the teacher report and compare its completion and skill counts with the debrief.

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

The [35-second demo](demo/portfolio-v1.mp4) shows both Clinic routes and the editor’s draft-to-export flow. The [validation and replay log](demo/validator-and-replay.txt) includes the two recorded Clinic attempts.

A real-time Godot 4.8 run on the development Mac (Apple M4, Compatibility renderer, 1152 × 720 window) averaged **114.5 FPS** across 2,654 Clinic board frames with a 120 FPS cap. The 95th-percentile frame time was **8.9 ms**. Both desktop exports built locally and the macOS release app passed its startup check.

- Record a Clinic run per route. Footbridge costs 1½ m and takes two trips. Cart crossing costs 2 m and takes one trip.
- Record a draft title edit, validation, test play, export, and reopening from Local Packs.
- Capture the output of `tools/validate-content.sh` along with the replay output for the recorded attempt. The replay command and database query are in the [README](../README.md#reproduce-a-mission-attempt).
- Record the keyboard-only and pointer-only flows, confirm that states remain clear in grayscale, and measure board FPS during map, question, and delivery updates on the development Mac.
- Build a tagged release candidate through the [workflow](../.github/workflows/verify.yml). On both macOS and Windows, launch the exported app, open Clinic Crossing, quit mid-mission, reopen, resume, and complete it. Record the tag and pack version before marking the release ready.
