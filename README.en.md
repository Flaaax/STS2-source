# Slay the Spire 2 source reference

[简体中文](README.md) · English

This repository contains decompiled [Slay the Spire 2](https://store.steampowered.com/app/2868840/Slay_the_Spire_2/) source for mod development and study.

## Versions

The default [main branch](https://github.com/Flaaax/STS2-source/tree/main) follows the latest archived version. Each version branch is a fixed snapshot. Select the branch that matches the game version you are targeting.

| Game branch | Current version | Source snapshot |
| --- | --- | --- |
| Stable | 0.111.1 | [0.111.1](https://github.com/Flaaax/STS2-source/tree/0.111.1) |
| Public beta | 0.115.0 | [0.115.0](https://github.com/Flaaax/STS2-source/tree/0.115.0) |

## Where to look

- [Game models](src/Core/Models/) contains definitions for cards, potions, enemies, and other game content.
- [English localization](localization/eng/) and [Simplified Chinese localization](localization/zhs/) map display text to localization keys. For example, search for **Intangible** to find the `INTANGIBLE_POWER` key.

## What is included

[GDRE Tools](https://github.com/GDRETools/gdsdecomp) was used to recover the project. The snapshots contain decompiled code, localization, configuration, Godot scenes and resource metadata, and other text assets. Binary artwork, audio, fonts, models, and build outputs are excluded.

## Archived versions

- [0.115.0](https://github.com/Flaaax/STS2-source/tree/0.115.0)
- [0.114.0](https://github.com/Flaaax/STS2-source/tree/0.114.0)
- [0.113.0](https://github.com/Flaaax/STS2-source/tree/0.113.0)
- [0.111.1](https://github.com/Flaaax/STS2-source/tree/0.111.1)
- [0.111.0](https://github.com/Flaaax/STS2-source/tree/0.111.0)
- [0.110.0](https://github.com/Flaaax/STS2-source/tree/0.110.0)
- [0.109.1](https://github.com/Flaaax/STS2-source/tree/0.109.1)
- [0.109.0](https://github.com/Flaaax/STS2-source/tree/0.109.0)
- [0.108.0](https://github.com/Flaaax/STS2-source/tree/0.108.0)
- [0.107.1](https://github.com/Flaaax/STS2-source/tree/0.107.1)
