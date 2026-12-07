# Creature Brains

> **Phase 16 update:** the brain no longer picks a mode (SeekLeaves, Hunt, Flee …). It scores (activity, target) pairs from 32 inputs (31 before 2026-12-07): the creature's own state plus the same 15 numbers for every target. See `Activities.md`. Brain costs and mutation work as described here.

Every creature body form has a small **neural network** as part of its DNA. It decides what the creature does.

## Modes

| Mode | What the creature does |
|---|---|
| **Wander** | crawls around exploring |
| **Seek leaves** | goes to a tree whose leaves it can reach and eats the leaves |
| **Seek bark** | goes to a tree and eats its bark |
| **Drink** | heads for wetter ground and drinks there, twice as fast as normal (creatures in other modes lap up water at half rate as they pass) |

## Inputs (what it senses)

Hunger, injury, thirst, how empty each nutrient store is (nitrogen, phosphorus, potassium, calcium, iron, sodium, sulfur), whether leaves it can reach are nearby, and how wet the ground is.

## How it decides

- Every day (and whenever it finishes eating) the brain scores all four modes.
- The creature does the best-scoring mode that's possible right now. If it wants leaves but none are within reach, it falls back to its next choice.
- **Network shape:** every input connects straight to every mode, plus an optional layer of *hidden neurons*. Hidden neurons let it learn combinations, like "seek leaves only if short of nitrogen **and** leaves are near".

## Bigger brains cost more

Each neuron and each connection costs energy every day:
- 0.04 per neuron (hidden neurons and the 4 mode neurons)
- 0.002 per connection

A founder's brain (2 hidden + 4 mode neurons, 86 connections) costs about 0.4 energy/day, roughly 8% of its body's upkeep. A big brain has to earn its keep through better choices.

## Behaviour evolves

When a creature's body mutates, its brain mutates too:
- about 20% of its connection weights shift a little;
- sometimes it gains or loses a hidden neuron (up to 12).

Behaviour, body and diet evolve together.

## Founder instincts

The first creatures arrive with sensible instincts so they survive long enough to evolve:
- seek leaves when short of nitrogen, potassium, phosphorus, iron or sodium (especially if leaves are near);
- seek bark when short of calcium or sulfur, or just hungry;
- drink when the water store falls below about 45%;
- otherwise wander.

## Where to see it

- **In the game:** click a creature. The inspector shows its mode, brain size and energy cost, a bar for each mode's score, and its strongest instincts.
- **Settings:** EvolutionSim → Creature brains (on/off, decision interval, neuron/connection cost, mutation strength, chance to add or remove neurons, max neurons).
