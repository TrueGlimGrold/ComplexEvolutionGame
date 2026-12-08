# Nutrition

> **Phase 20 note (2026-12-07):** a tissue trait **intake** (0..1, paid in potassium): the tissue takes in whatever it touches (soil water and minerals in the ground, food above it). **Light** is the only sense left; other senses in old saves and assets are dropped and cost nothing. A tissue's colour comes from its properties (see VisualsAndSound.md).

## The 10 nutrients

| Nutrient | Where it comes from |
|---|---|
| **Sunlight** | Energy. Plants absorb it; creatures get it as the stored energy in what they eat. |
| **Water** | Water cells, damp ground, food. |
| **Protein** | Only inside creatures. Since 2026-12-07 only strong muscle needs it, and the only way to get it is to eat another creature (it can no longer be built from nitrogen). |
| **Nitrogen** | Ground + tissues |
| **Phosphorus** | Ground + tissues |
| **Potassium** | Ground + tissues |
| **Calcium** | Ground + tissues |
| **Iron** | Ground + tissues |
| **Sodium** | Ground + tissues |
| **Sulfur** | Ground + tissues |
| **Oxygen** | Air |
| **Carbon Dioxide** | Air |

## Each trait uses one nutrient

| Trait | Nutrient | Why |
|---|---|---|
| Density | **Iron** | heavy tissue = heavy minerals |
| Hardness | **Calcium** | bone, shell |
| Toughness | **Sulfur** | sulfur bridges bind fibres together |
| Surface area | **Water** | more surface, more evaporation |
| Mass | **Sunlight** | energy to keep every kg alive |
| Absorption | **Potassium** | potassium pumps drive uptake |
| Neutralization | **Iron** | iron enzymes break poisons down |
| Elasticity | **Water** | water-filled tissue stretches |
| Tensile strength | **Nitrogen** | fibres of every tissue. Muscle stronger than plain muscle (0.3 MPa) also needs protein: ((strength ÷ 0.3)² − 1) × 0.05 × base upkeep × 0.3 kg a day per kg of muscle (2026-12-07) |
| Sensory | **Sodium** | nerve signals run on sodium |
| Lifespan | **Phosphorus** | DNA repair keeps tissue going |
| Grip | **Sulfur** | sulfur-rich pads, claws, sticky hairs |
| Regeneration | **Nitrogen** | building new cells |
| Chemical resistance | **Calcium** | calcium barriers buffer acid and salt |
| Thermal conductivity | **Water** | watery tissue carries heat |
| Metabolic maintenance | — | the total of all of the above |

Plants use **nitrogen** wherever creatures use protein, since protein only exists in creatures.

**Type** is not a trait. It is only the ID of the tissue/material (bark1, leaves1…), the name all its values are stored under, so it uses no nutrient.

## How it works

- **Cost.** Every trait costs energy (sunlight) per kg per day, growing with the square of the trait. It also uses its own nutrient in proportion to that cost. Energy costs are the same as before this system, so balance is unchanged.
- **Content.** Every living tissue holds a small baseline of each ground nutrient (creature tissue also holds protein), plus more of the nutrients its traits use. Hard bark is rich in calcium; senses make tissue rich in sodium. What a tissue contains is what eating it gives.
- **Creatures** keep a store of each nutrient: about 120 days' worth (minerals held in the body), and 10 days of water. Tissues use it up daily and food refills it.
  - When a store is empty, the creature loses health every day until it finds that nutrient. It dies of malnutrition after about 20 days.
  - Protein (2026-12-07): only strong muscle needs it, and only eating other creatures gives it. A creature with strong muscle and no meat runs short of protein and suffers malnutrition like any other shortage. A nutrient it doesn't need at all reads as a full store to its brain.
  - **What a body gives when eaten:** its nutrient profile, from what its tissues are made of (the baseline every cell holds, creature cells' protein, and more of what their traits use). Strong-muscled bodies hold the most protein. The inspector's Body tab shows it per kg.
  - **Healing** builds new cells from nitrogen (it used protein before 2026-12-07, so plant eaters still heal).
  - Water also comes from burning food and from drinking on damp ground.
  - A creature with low stores can't reproduce. A baby starts with three-quarter-full stores, taken from its parent. A parent can breed once no store is below 15%.
  - At a tree, a creature eats **leaves or bark**, whichever gives more of what it's short of right now.
- **The gut** takes in a share of each nutrient. It always gets a small share; evolving an absorption trait for a nutrient raises it, at an energy cost.

## Where the nutrients are (default trees)

- **Leaves:** rich in nitrogen, phosphorus, potassium, iron and sodium. Low in calcium and sulfur.
- **Bark:** rich in calcium and sulfur. Poor in almost everything else.

So a creature must eat both. A creature that can't reach leaves lives on bark and runs out of nitrogen, phosphorus, potassium and iron. Eating other creatures (later) gives protein directly.

## Settings (EvolutionSim → Creature nutrition)

| Setting | What it does |
|---|---|
| Creature nutrition | on/off |
| Nutrient reserve days | how many days of each nutrient a body can store |
| Water reserve days | how many days of water a body can store |
| Malnutrition days | how long a creature survives with an empty store |
| Creature drink per day | water a creature can drink per day on the wettest ground |
| Breeding store fraction | how full the stores must be to reproduce |
