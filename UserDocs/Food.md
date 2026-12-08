# Food and diet (Phase 4)

> **Phase 19 update:** there are no trees, so no bark or leaves to graze. Every body that eats bites other bodies (rooted or moving, alive or dead) and drinks water. The tables below are kept as history.
>
> **Phase 16 update:** fruit is gone (no fruit piles, no `fruitInvestment`, no seeds carried in guts). Eating is the universal **Eat** activity aimed at a tree, a body, a carcass or water; a small body may be swallowed whole. See `Activities.md`.
>
> **Phase 18:** `FoodKind.Fruit` is gone too: foods are leaves, bark and meat (step 175).

## What creatures can eat

| Food | Where | Good for | Hardness |
|---|---|---|---|
| Bark | any tree trunk | energy (60% digestible fibre), calcium, sulfur | hard |
| Leaves | only trees whose leaves hang within the creature's reach | energy, nitrogen, potassium | soft |
| Fallen fruit | on the ground under fruiting trees | lots of energy (1.3× leaves), leaf nutrients | very soft |
| Meat | carcasses of dead creatures | protein (15%), the dead body's minerals | the dead creature's skin, halved |

## Digestion (step 44)

Each part of a food is digested by its own gut trait:

- **Stored energy** (sugar, starch, fibre) × how digestible the food is × the gut's **energy absorption**. A default gut gets 60%, exactly as before.
- **Protein** goes by the gut's **protein absorption**. It refills the protein store first, and what's left over is burned for energy.
- **Every other nutrient** goes by its own absorption, as before.

So a gut built for plants (high energy absorption) and a gut built for meat (high protein absorption) are now different evolutionary choices.

## Balanced diet (step 45)

- A creature whose scarcest nutrient store is below 20% full heals slower, in proportion. At 10% full it heals at half speed.
- It also needs up to 1.5× the energy before it can breed.
- An empty store still damages it every day (malnutrition), as before.

## Carcasses (step 47)

A dead creature lies where it died as meat for 30 days. It shrinks as it rots, returning its nutrients to the ground bit by bit, as in Phase 3's decomposition. Whatever is eaten goes to the eater instead.

## Settings

Under **Food: fruit, carcasses, balanced diet**: fruit on/off, fruit energy, fruit lifetime, gut passage days, carcasses on/off, carcass days, diet comfort fill.

## Test

**Run Food Test** (headless only, with `-executeMethod`; removed from the menu 2026-12-07) checks:

- digestion: same energy as before for a default gut; energy absorption helps with plants; protein absorption helps with meat only;
- the diet factor;
- fruit dropped, eaten, and seeds carried and sprouted;
- every kg eaten is recorded in a form's diet;
- carcasses rot into the ground;
- save/load keeps the food.

Headless switches: `-food off` (no fruit or carcasses), `-diet off`.

## Known results (150-year runs, seeds 1–4)

- **Fruit gets eaten and spreads trees.** Creatures get 10–50% of their diet from fruit. In seed 1, 1,400 seeds were carried and 900 sprouted.
- **Creatures still die out in every seed**, but they last longer: seed 1 had 134 births and survived about 90 years.
- **Why:** the default creature barely profits from eating. It is 224 kg with an upkeep of 5 energy per day, and bark gives it at most about 10 per day while eating. Fruit is about 10× better, but it's patchy, and creatures crawl only about 1.3 m a day. Most fruit (around 90%) rots before a creature reaches it.
- **Whether a population takes off** depends on early luck with only 8 founders.
