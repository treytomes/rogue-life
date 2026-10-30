# AGENTS.md

Rogue Life is a .NET 10 solution with an Avalonia 12.1.4 desktop app, a platform-neutral simulation Core project, an xUnit test project, and a headless harness. There is no lint/format config and no CI; verification is `dotnet build RogueLife.sln` plus `dotnet test RogueLife.sln`.

## Build and run

- Build: `dotnet build RogueLife.sln`
- Run the tests: `dotnet test RogueLife.sln`
- Run the UI: `dotnet run --project src/RogueLife`
- Run a headless simulation: `dotnet run --project src/RogueLife.Harness -- --ticks 1`
- Verify changes with a build, the tests, and a short UI or harness run as appropriate.
- Do not add `DOTNET_ROLL_FORWARD`; the project targets the installed `net10.0` runtime.
- Long runs are expensive. The harness advances roughly 3-4 ticks per second, so one simulated day (1,440 ticks) takes minutes and a 30-day run (43,200 ticks) takes hours. Budget for that before launching multi-seed experiments.

## Simulation architecture

- `src/RogueLife/Program.cs` builds the Avalonia app; `src/RogueLife/App.axaml.cs` creates `Views/MainWindow`.
- `src/RogueLife.Core/` contains the platform-neutral simulation model, cells, entities, behaviors, and world generators. Keep Avalonia and Prism types out of Core.
- `src/RogueLife/Hosting/AppHostBuilder.cs` is the UI composition root. The Generic Host owns DI registrations; keep hosting and container dependencies out of Core.
- `src/RogueLife.Harness/` is the console entry point for headless simulation runs. It references Core and owns a separate host builder; it must not reference Avalonia or Prism.
- Run a headless sample with `dotnet run --project src/RogueLife.Harness -- --ticks 1`. It writes a JSON `RunSummary` to stdout and sends logs to stderr / the configured rolling file.
- The repository-root `appsettings.yaml` is found by walking up from the executable directory. Options: `--ticks`/`-t`, `--seed`/`-s`, `--generator`/`-g` (`cavern` or `spacious`), `--config`/`-c`, `--log-level`, `--verify-replay`, `--verify-save-load`, `--metrics-path`, and `--metrics-interval-ticks`. The UI tick interval is runtime-configurable, while each model tick remains one simulated minute.
- Seed resolution is command line, then `Simulation:Seed`, then a random 64-bit value; the resolved seed and its source are reported in the summary and logs.
- `--metrics-path` appends one JSON Lines record per interval (`PopulationMetrics`: counts by age/sex, pregnancies, average hunger and thirst, algae biomass, and cumulative `ReproductionEvents`). The first record is written before tick 1 and a final record after the last tick.
- `--verify-replay` reruns the same seeded scenario and requires an identical state hash; `--verify-save-load` saves a mid-run checkpoint, reloads it, and requires the continued run to match. Both throw on mismatch instead of reporting a soft failure.
- `SimulationStateHasher` (harness) and `WorldSimulation.CaptureState`/`FromSavedState` plus `SimulationStateFile` (Core) back those checks; saved state carries the rules version and is rejected when it does not match `WorldSettings.RulesVersion`.
- Microsoft.Extensions.Logging is routed through Serilog. Keep the console sink and daily rolling file sink configured by `Serilog` in the root YAML; relative `LogDirectory` paths resolve beside the active configuration file.
- `src/RogueLife/ViewModels/MainWindowViewModel.cs` owns the `WorldSimulation` and a `DispatcherTimer` whose interval comes from `Runtime:TickIntervalMilliseconds` (100 ms by default):
  - On each timer tick, call `WorldSimulation.Tick()` when running or stepping.
  - `Tick()` advances `WorldTime` by one minute and advances `AnimationTime`/`TickCount`. Cells calculate from an immutable prior-state snapshot in parallel, then commit together; entities decide from one post-cell-commit snapshot, then resolve intents sequentially in rotating stable-ID priority order (65,536 cells).
  - Put cell logic in `WorldCell.CalculateNextState`, and entity decision logic in `Entity.Decide` or behaviors; resolve effects in `Entity.Resolve`. Avoid unsynchronized shared mutable state; use the run-owned `IWorldState.Random` source.
- `src/RogueLife.Core/Simulation/WorldSimulation.cs` implements `IWorldState`, the seam shared by cells, entities, behaviors, and generators. World data lives in `WorldCellCollection` and `EntityCollection`.
- `WorldSettings.RulesVersion` is 2. Version 2 adds reproduction: `WorldSimulation.ResolveReproduction` handles maternal pregnancy loss, due births with floor placement, and daily conception attempts after entity intents resolve. Parameters live in `ReproductionRules`; cumulative outcomes live in `ReproductionEventState` and are part of saved state.
- `EntityDecisionSnapshot` is the immutable per-tick view of every entity (position, direction, needs, age, maturity, gender, reproduction readiness). Behaviors must read it instead of other entities' live state.
- `WorldGenerator` exposes `BuildWorld` + `PlaceEntities`; `CavernGenerator` is active (chosen in `MainWindowViewModel`), `SpaciousCavernGenerator` is the alternate. Both live in `src/RogueLife.Core/World Building/`.
- Cells (`src/RogueLife.Core/Cells/`) model terrain/environment: `FloorWorldCell` (algae/temperature/humidity), `WaterSourceCell`, `WallWorldCell`, and `BorderWorldCell` (day/night heat source).
- Entities run an ordered, first-wins behavior list built in `OinkEntity` through `BehaviorFactory`; behaviors live in `src/RogueLife.Core/Entity Behaviors/`. The order is old-age death, thirst, hunger, mate attraction, separation, alignment, wander, cohesion. `EntityMateAttractionBehavior` is male-only: it steers a need-eligible male toward the nearest living, mature, eligible female and returns false otherwise.
- World dimensions and temperature constants are in Core's `WorldSettings`; screen dimensions are in the UI's `LifeAppSettings`. Some generator code still hardcodes 256 (e.g. `CavernGenerator.PlaceEntities`); use `Cells.Width`/`Cells.Height` in new code.

## Tests

- `src/RogueLife.Tests/` is an xUnit project (`xunit` 2.9.3 with `Microsoft.NET.Test.Sdk` and `xunit.runner.visualstudio`). Run it with `dotnet test RogueLife.sln`.
- xUnit only discovers methods marked `[Fact]` or `[Theory]`; an unattributed public method silently never runs. `[TestClass]`/`[TestMethod]` are MSTest and must not come back.
- `RogueLife.Core` exposes internals to `RogueLife.Tests` through `InternalsVisibleTo`, so internal rules, snapshots, and entity state are testable without widening the public API.
- Tests are deterministic by construction: `ReproductionTestWorldGenerator` builds a minimal world, `ConstantRandom` pins random outcomes, and entities are aged by restoring a captured save state rather than ticking forward.
- Keep tests free of Avalonia and Prism; they cover Core simulation rules only. A test that needs a specific seeded population belongs in the harness instead.

## UI and rendering

- `Views/WorldView.cs` is a custom Avalonia `Control` that reads model state and renders visible cells/entities. It owns input, water animation, and selected-entity blinking; simulation classes must not draw.
- `Views/MainWindow.axaml` contains the toolbar, `ScrollViewer` + `WorldView`, and fixed-width `DetailsPanel`. XAML files use `.axaml` and `x:DataType` for compiled bindings.
- Use `Prism.Core` (`BindableBase`, `DelegateCommand`) for MVVM; do not hand-roll property-change or command helpers.
- `Rendering/RgbColor.cs` is the UI-free color type; convert to `Avalonia.Media.Color` only inside the renderer.

## Conventions and gotchas

- No SadConsole, SadRogue, MonoGame, Avalonia, or Prism types in `Simulation/`.
- World positions use `System.Numerics.Vector2`; UI/grid coordinates use integers or Avalonia `Point`. Don't mix them.
- `WorldCellCollection`'s indexer returns `null` for out-of-bounds coordinates instead of throwing; missing cells are treated as movement-blocking by `IsMovementBlocked`.
- `EntityCollection` is a linear list and entity positions are floats; lookups are distance-based, not grid-indexed.
- Match each file's existing spacing: most use spaces and `#region` blocks, while `CavernGenerator.cs` uses tabs.
- Population results written under `logs/` are local experiment output and are git-ignored; do not cite them as committed artifacts.






