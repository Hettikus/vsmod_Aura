# Aura changelog

## 1.0.0 — Unreleased

The first public release is in preparation. [Live verification and publishing](checklist1.0.md) remain open. No private development world is required for installation.

### Release preparation

- Separated the [player guide](Readme.md), [server guide](Server.md) and [developer reference](DEVELOPERS.md).
- Added [Aura Sample](MinimalProvider.md), a standalone provider with a custom timed operation. AuraTestProvider remains a separate tool for multiplayer testing.
- Added [source and package checks](Release.md) and a portable functional test archive.

## 0.5.77 — Development build

- Split hot-item handling into `aura:heatResistHold` and `aura:heatResistCraft`. Providers using the previous combined operation must [replace it](Contracts.md#hot-item-permissions-in-0577). The save layout and public C# API are unchanged.
- Updated the effect schema and test provider to cover all 36 built-in operations.

## Earlier development milestones

| Version | Change |
| --- | --- |
| 0.5.76 | Recorded the public API, effect JSON and save format baselines. |
| 0.5.75 | Organized the 29 IMM settings into five sections. |
| 0.5.68–0.5.74 | Added performance and cleanup tests. Reduced repeated work in resistance handling, deferred updates and area removal. |
| 0.5.65–0.5.67 | Added bulk removal, power scaling, the editor schema and validation diagnostics. |
| 0.5.61–0.5.64 | Added structured application results, previews, capability queries and isolated patch groups. |
