# Genomes and save files

> **Phase 19 note (2026-12-07):** there are no trees any more. Every living thing is a body in one population, run by one engine; a body that stays put and lives on light and soil is just a body whose tissues do that. Where this page talks about trees, read "rooted bodies"; the tree engine, its genomes and its drawing are gone.

Every organism is now plain numbers. No Unity assets are needed to build, copy, mutate or save one.

## What a genome is

A genome is **a base seed plus the genes that differ from that base**.

- **Base seed (one int):** which starting organism it descends from.
  - `0` is the built-in default creature or tree, with values from `TissueDefaults`.
  - If you edit the tissue assets in `Assets/Materials/Tissues`, the starting organism becomes a new base. Its number is a hash of its genes, and its full genes are written once into every save file.
- **Changed genes:** named numbers, such as `gut.hardness=3.4` or `plan.joint.0.position=0.55`.

Text form: `base:key=value;key=value`. For example, `0:` is the default creature, and `0:skin.grip=0.71` is the default creature with grippier skin.

| | Genes in total | Typical changed genes |
|---|---|---|
| Tree | 114 (shape + roots, bark and leaf tissues) | about 7 |
| Creature | 177 (plan + gut, muscle and skin tissues + brain) | about 70 |

Creatures differ in more genes because every brain mutation nudges about 20% of the brain's weights. Body traits alone change only a gene or two per mutation.

## Where it lives in code

- `Organism/Tissue.cs`: a tissue as plain data. All the cost and nutrition maths moved here.
- `Organism/TissueMaterial.cs`: now only the asset version of a tissue.
  - `ToTissue()` turns an asset into plain data.
  - `ForInspection(tissue)` makes a temporary asset when you want to look at one tissue in the Inspector. The simulation never creates assets.
- `Organism/TissueDefaults.cs`: the built-in starting tissues.
- `Organism/Genes.cs`: the flat gene list and the compact form (`CompactGenes`).
- `Creatures/CreatureGenome.cs`:
  - `form.genome` holds a form's genome;
  - `genome.ToForm()` rebuilds the form;
  - `CreatureForm.CreateDefault()` builds the default creature.
- `Evolution/TreeDNA.cs`: `TreeSeedGenome`.
  - `variant.code` holds a variant's genome. It is kept after the variant goes extinct.
  - `code.ToDNA()` rebuilds the DNA.

## Saving and loading a population

- **In play mode:** the HUD has a **Save name** box and **Save population** / **Load population** buttons.
- **Where files go:** `Saves/<name>.json`, next to the Assets folder.
- **What a file holds:**
  - the genome bases;
  - every tree line and variant (as genomes);
  - every living tree: position, stage, age, energy, health;
  - every creature form: genome, plus its walk if it is alive;
  - every creature: position, age, energy, health, nutrient stores;
  - the clock and the counters.
- **What's rebuilt rather than saved:** bodies, stats and meshes are rebuilt from the genomes. The world map is regenerated from its seed.
- **What isn't kept:**
  - The random number stream. A loaded run continues correctly, but it won't replay the original run exactly.
  - What each creature was in the middle of doing. Creatures make a fresh decision after loading.
- **Gait races after loading:** saved walks are reused. A form whose race was still queued races again in the background.

## Test

**Run Genome Test** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) checks:

- that 300 mutated creatures and 120 mutated trees rebuild from their genomes with **identical** stats;
- that the text form rebuilds them exactly;
- that a 25-year run creates no tissue assets;
- that a saved population loads with the same trees, creatures and bodies, and keeps running.
