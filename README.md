# Rogue Life

An artificial life terrarium that takes place in a roguelike-inspired dungeon.

## Controls

Click-and-drag with the middle mouse button on the world display to move it around.  Or you can use the scrollbars.

Left-click or drag on a cell to load the cell and entity details into the side panel.  Right-click a floor cell to toggle its algae.

The toolbar at the top of the screen can be used to run the simulation, pause it, and then step it one tick at a time.  It also displays the current world time.  One minute passes for each tick.

Press F11 to toggle fullscreen.

## Environment

The "dungeon" is a 256x256 tile room filled using a cellular-automata based cavern generator, which I have modified to generate pools of water.
The border wall will emit either heat or cold throughout the day.  The heat dissipates into the room. When water begins to heat, it lets off steam,
which will raise the humidity that dissipates throughout the room.  There are stone pillars scattered around the room that will slow down the passage of heat.
Water will also slow the spread of heat.

### TODO
* It would be neat if the entire world wrapped around on itself, and the UI allowed the user to keep scrolling in one direction forever.
  I would need to reconfigure the heat sources to be in the middle of the space instead of the perimeter, since there would be no perimeter.
  Maybe convert a couple of the stone regions to border blocks?
* Implement z-levels.  Maybe have level 0 wrap back around to the bottom of the dungeon?  Implement BSP dungeons on some of the levels?
  I'll need a [better data structure](https://en.wikipedia.org/wiki/Octree) to hold my entities.
* I've begun implementing the concept of what % of a cell is filled up.  It affects whether and how fast a cell can be passed through.
  Entity sizes will affect this %.

## Lifeforms

### Algae

The algae cells are at the bottom of the food chain.  They roughly follow the rules of Conway's Game of Life, modified to use floating point values.
The cells are affected by temperature and humidity.  Too hot and they burn, too cold and they stop moving.

#### TODO
* Increased growth by feeding on oink corpses.

### Oinks

* Oinks feed on algae.
* They get hungry fast, and thirsty a bit slower.
* They will move in flocks following the Boids algorithm.
* They die.  Lifespan is 12 days, then each day the dice is rolled to see if that will be the day they die.  The dice is more weighted with each passing day, reaching certainty by day 24.
* They drop useless corpses when they die.
* They grow up, at 1/4 of their life span (3 days).
* There are boy oinks and girl oinks.  Mature Oinks reproduce under rules version 2: a female attempts once per simulated day, needs must be at or below 50%, and an eligible male must be within 2 cells.  Conception probability follows an age curve and is reduced by crowding; gestation and the post-birth cooldown are 3 days each.
* Mature, eligible males seek mates: mate attraction steers them toward the nearest living, mature female who is not pregnant and out of cooldown, so it takes priority over flocking but not over thirst or hunger.
* Hunger and thirst drive behavior only; old age is the sole cause of death.  Long-run population size is therefore set by births against the 12-day lifespan rather than by starvation.

#### TODO
* Temperature sensitivity, wetness sensitivity, sense of smell (partially implemented).

#### Sense of smell?

We can see far into the distance, but not around corners.  We can smell around corners, but not long-distance.  How best to represent this fact?

### TODO

* I like the idea of making an Ant lifeform.  It would give me a chance to explore pheromone trails.  Ants are purely herbivores, while oinks are omnivores, so
  the oinks can feast on algae and ants.  It would also mean building in some type of conflict management between species.

## Headless population experiments

Run the deterministic simulation harness with a fixed seed and record daily
population metrics as JSON Lines:

```sh
dotnet run --project src/RogueLife.Harness -- --ticks 43200 --seed 1 --metrics-path logs/population-seed-1.jsonl
```

Each record includes total/living/dead Oinks, age and sex counts, pregnant
females, average hunger/thirst, algae biomass, and cumulative reproduction
counters. The file includes an initial snapshot and a final snapshot; use
`--metrics-interval-ticks` to change the sampling interval (default 1440 ticks,
one simulated day). The harness tick duration is one simulated minute.

A 30-day run is 43,200 ticks and takes hours of wall-clock time, so start with a
short run while iterating and reserve full experiments for parameters you intend
to judge.

Harness options:

| Option | Purpose |
| --- | --- |
| `--ticks`, `-t` | Ticks to run; overrides `Harness:Ticks`. |
| `--seed`, `-s` | Run seed; overrides `Simulation:Seed`, otherwise a random seed is generated and reported. |
| `--generator`, `-g` | `cavern` (default) or `spacious`. |
| `--scenario` | Population preset: `baseline` (seeded 50-99), `sparse` (10), or `dense` (200). |
| `--initial-population` | Set a fixed population from 0 to 1,000,000; overrides the scenario preset. Also configurable as `Harness:InitialPopulation`. |
| `--width`, `--height` | World dimensions in cells (3-2048 each); override `Harness:WorldWidth` and `Harness:WorldHeight`. |
| `--metrics-path` | Write JSON Lines population metrics to this file. |
| `--metrics-interval-ticks` | Sampling interval, default 1440 (one simulated day). |
| `--snapshot-directory` | Write saved-state checkpoints into this directory, including tick zero and the final tick. |
| `--snapshot-interval-ticks` | Checkpoint interval, default 1440 ticks; also configurable as `Harness:SnapshotIntervalTicks`. |
| `--ensemble-seeds` | Run an intentionally varied ensemble from distinct comma-separated seeds, such as `1,2,3`. |
| `--population-sweep` | Compare comma-separated initial populations across every ensemble seed; requires `--ensemble-seeds`. |
| `--verify-replay` | Rerun the same seeded scenario and fail unless the state hash matches. |
| `--verify-save-load` | Save a mid-run checkpoint, reload it, and fail unless the continuation matches. |
| `--config`, `-c` | Use a different `appsettings.yaml`. |
| `--log-level` | Override the Serilog minimum level. |

The harness prints a JSON run manifest to stdout with the source revision and
working-tree status, rules and model parameters, initial/final hashes, seed,
scenario, population setting and realized starting population, dimensions,
ticks, counts, algae biomass, and verification results. It logs to
stderr plus the rolling file under `logs/`. Metrics and log output are local
artifacts and are not committed.

Single-run output identifies itself as `single-seeded-run`; `--verify-replay`
checks that one input set repeats exactly. Ensemble output identifies itself as
`stochastic-ensemble`, lists every seed and replicate result, and reports means,
sample standard deviations, and extinction counts per population setting. Each
ensemble member remains deterministic for its own seed. Metrics and snapshot
files are disabled in ensemble mode so replicate outputs cannot overwrite each
other.

### Observed baseline behavior

Two fixed seeds (1 and 2) have been run for 30 simulated days. Before mate
attraction existed, both populations went extinct around day 20 with zero
births because ready females never had a male within the 2-cell mating radius.
With mate attraction both runs produced offspring (65 and 37 births), peaked
mid-run, and were still declining at day 30 (39 and 19 Oinks). The population
is not yet stable, and the next limiting factor appears to be the age-based
conception curve, which is calibrated against a 24-day lifespan while Oinks die
from age 12 days onward.

## Tests

The model checks are xUnit tests in `src/RogueLife.Tests`:

```sh
dotnet test RogueLife.sln
```

They cover the version 2 reproductive cycle (conception gates, birth placement,
deferred placement, pregnancy loss) and mate attraction, using small
deterministic worlds and fixed random streams.

## Toolchain

This project is written in C# on .NET 10.0, using Avalonia for the desktop UI and custom tile rendering. Tests use xUnit with `Microsoft.NET.Test.Sdk`.

## References

* [Avalonia](https://avaloniaui.net/)
* [RogueSharp Git](https://github.com/FaronBracy/RogueSharp)
* [GoRogue Git](https://github.com/Chris3606/GoRogue#doryen-library-libtcod)
* [Boids](https://en.wikipedia.org/wiki/Boids)
