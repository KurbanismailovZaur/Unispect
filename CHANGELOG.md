# Changelog

## 1.0.2 (2026-12-23)

- Recheck conditions for every selected object and parent before committing an edit.
- Reject stale dropdown choices and reference changes. Preserve pending inspector edits.
- Diagnose invalid slider limits and animator sources, including projects without the Animation module.
- Extend Edit Mode coverage for mixed selections, group toggles, open menus and Undo.

## 1.0.1 (2026-12-23)

- Keep nested fields of reference keys read-only in dictionaries edited through reflection. Check replacement keys against the existing comparer before committing a change.
- Respect visibility and edit conditions on toggle group headers across the entire selection. Recheck permissions before writing.
- Report incompatible comparisons, dropdown sources and visibility flags in validation results.
- Cover the fixes with nine additional Edit Mode test cases.

## 1.0.0 (2026-12-23)

- Build UI Toolkit inspectors for MonoBehaviours, ScriptableObjects and editor windows.
- Search field names, groups and values. Edit mixed selections with per-target conditions.
- Filter, sort, copy and edit paged collections and native Unity 6.7 dictionaries.
- Preview managed reference changes, transfer compatible fields and recover supported values from missing records.
- Run actions with parameters, confirmation, progress reporting and cooperative cancellation.
- Validate a selection, changed assets or the project. Review repairs, apply them with grouped Undo and export JSON.
- Add custom drawers, processors and validators through the editor API.
- Include interactive examples, Edit Mode tests and English and Russian guides.
